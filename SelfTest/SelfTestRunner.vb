Imports System.Collections.Generic
Imports System.IO
Imports System.Security.Cryptography

' ダミーWAVだけを使い、音量差判定・音割れ検出・読み取り専用を検証する。
' 実録画ファイルには触れない。
Public Module SelfTestRunner
    Private _passed As Integer
    Private _failed As Integer
    Private ReadOnly _lines As New List(Of String)

    Public Function Run(outputDir As String) As Integer
        _passed = 0 : _failed = 0 : _lines.Clear()
        Directory.CreateDirectory(outputDir)
        Try
            RunAll(outputDir)
        Catch ex As Exception
            Check(False, "例外なく完了", ex.ToString())
        End Try
        _lines.Insert(0, "selftest (" & Edition.EditionName & "): " & _passed.ToString() & "/" &
                      (_passed + _failed).ToString() & " 合格")
        File.WriteAllLines(Path.Combine(outputDir, "selftest-report.txt"), _lines, New Text.UTF8Encoding(False))
        Console.WriteLine(_lines(0))
        Return If(_failed = 0, 0, 1)
    End Function

    Private Sub Check(condition As Boolean, name As String, Optional detail As String = "")
        If condition Then
            _passed += 1
            _lines.Add("PASS " & name & If(detail = "", "", " (" & detail & ")"))
        Else
            _failed += 1
            _lines.Add("FAIL " & name & If(detail = "", "", " (" & detail & ")"))
        End If
    End Sub

    Private Sub RunAll(dirPath As String)
        ' マイク相当: 振幅0.5の正弦波(RMS約-9.0dB、ピーク-6.0dB)
        Dim micPath = Path.Combine(dirPath, "dummy-mic.wav")
        WriteWav16(micPath, 48000, 2, 2.0, Function(t) 0.5 * Math.Sin(2 * Math.PI * 440 * t))
        ' ゲーム相当: 振幅0.14(RMS約-20.1dB、マイクとの差約11.1dB)
        Dim gamePath = Path.Combine(dirPath, "dummy-game.wav")
        WriteWav16(gamePath, 48000, 2, 2.0, Function(t) 0.14 * Math.Sin(2 * Math.PI * 330 * t))
        ' BGM相当: 振幅0.02(RMS約-37.0dB、差約28dBで小さすぎ)
        Dim bgmPath = Path.Combine(dirPath, "dummy-bgm.wav")
        WriteWav16(bgmPath, 48000, 2, 2.0, Function(t) 0.02 * Math.Sin(2 * Math.PI * 220 * t))
        ' 音割れ: 0.5〜1.0秒だけ振幅1.5を1.0で頭打ち
        Dim clipPath = Path.Combine(dirPath, "dummy-clip.wav")
        WriteWav16(clipPath, 48000, 1, 2.0, Function(t)
                                                 Dim amp = If(t >= 0.5 AndAlso t < 1.0, 1.5, 0.4)
                                                 Return Math.Max(-1.0, Math.Min(1.0, amp * Math.Sin(2 * Math.PI * 440 * t)))
                                             End Function)
        ' 無音
        Dim silencePath = Path.Combine(dirPath, "dummy-silence.wav")
        WriteWav16(silencePath, 48000, 2, 1.0, Function(t) 0.0)

        Dim hashBefore = HashOf(micPath)
        Dim mic = Analyzer.AnalyzeFile(micPath)
        Check(mic.ErrorMessage = "" AndAlso mic.Tracks.Count = 1, "WAV自前解析(マイク)", mic.ErrorMessage)
        Check(Math.Abs(mic.Tracks(0).RmsDb - (-9.03)) < 0.3, "平均音量(RMS)測定", mic.Tracks(0).RmsDb.ToString("0.00"))
        Check(Math.Abs(mic.Tracks(0).PeakDb - (-6.02)) < 0.3, "最大音量(ピーク)測定", mic.Tracks(0).PeakDb.ToString("0.00"))
        Check(mic.Tracks(0).ClipSamples = 0, "音割れなし検出")
        Check(HashOf(micPath) = hashBefore, "解析後もファイル不変(読み取り専用)")

        Dim game = Analyzer.AnalyzeFile(gamePath).Tracks(0)
        Dim bgm = Analyzer.AnalyzeFile(bgmPath).Tracks(0)
        mic.Tracks(0).Role = TrackRole.Mic
        game.Role = TrackRole.Game
        bgm.Role = TrackRole.Bgm
        Dim tracks As New List(Of TrackStats) From {mic.Tracks(0), game, bgm}
        Dim report = BalanceJudge.Judge(tracks)
        Check(report.HasMic, "マイク基準の特定")
        Check(report.Items.Count = 2, "バランス項目数")
        Dim gameItem = report.Items(0)
        Check(Math.Abs(gameItem.DiffDb - 11.07) < 0.4, "マイク-ゲーム音量差", gameItem.DiffDb.ToString("0.00"))
        Check(gameItem.Judge = Verdict.Good, "ゲーム差11dBは○判定", gameItem.Advice)
        Dim bgmItem = report.Items(1)
        Check(bgmItem.Judge = Verdict.Bad, "BGM差28dBは×判定", bgmItem.Advice)
        Check(bgmItem.Advice.Contains("上げてください"), "小さすぎる場合の上げアドバイス", bgmItem.Advice)

        ' ゲームが大きすぎるケース(差2dB)
        Dim loudGame As New TrackStats With {.Role = TrackRole.Game, .Title = "game", .RmsDb = mic.Tracks(0).RmsDb - 2}
        Dim loudReport = BalanceJudge.Judge(New List(Of TrackStats) From {mic.Tracks(0), loudGame})
        Check(loudReport.Items(0).Judge = Verdict.Bad, "ゲーム差2dBは×判定")
        Check(loudReport.Items(0).Advice.Contains("下げてください"), "大きすぎる場合の下げアドバイス", loudReport.Items(0).Advice)
        Check(BalanceJudge.JudgeDiff(9, 6, 12) = Verdict.Good, "目標範囲内は○")
        Check(BalanceJudge.JudgeDiff(14, 6, 12) = Verdict.Caution, "目標+2dBは△")
        Check(BalanceJudge.JudgeDiff(20, 6, 12) = Verdict.Bad, "目標+8dBは×")

        Dim clip = Analyzer.AnalyzeFile(clipPath).Tracks(0)
        clip.Role = TrackRole.Mic
        Check(clip.ClipSamples > 0, "音割れサンプル検出", clip.ClipSamples.ToString())
        Check(clip.ClipSegments.Count >= 1, "音割れ区間検出", clip.ClipSegments.Count.ToString())
        If clip.ClipSegments.Count >= 1 Then
            Check(Math.Abs(clip.ClipSegments(0).StartSec - 0.5) < 0.1, "音割れ区間開始位置",
                  clip.ClipSegments(0).StartSec.ToString("0.00"))
            Check(clip.ClipSegments(0).EndSec > 0.9 AndAlso clip.ClipSegments(0).EndSec < 1.1,
                  "音割れ区間終了位置", clip.ClipSegments(0).EndSec.ToString("0.00"))
        End If
        Check(BalanceJudge.ClipVerdict(clip) = Verdict.Bad, "音割れ多い場合は×判定")
        Check(BalanceJudge.ClipAdvice(clip).Contains("入力ゲイン"), "音割れ対策アドバイス")

        Dim silence = Analyzer.AnalyzeFile(silencePath).Tracks(0)
        Check(silence.RmsDb <= -119, "無音は平均-∞扱い", silence.RmsDb.ToString("0.0"))
        Check(silence.SilencePercent > 99, "無音割合100%", silence.SilencePercent.ToString("0.0"))

        ' 24bit / float32 WAV
        Dim wav24Path = Path.Combine(dirPath, "dummy-24bit.wav")
        WriteWav24(wav24Path, 48000, 1, 1.0, Function(t) 0.25 * Math.Sin(2 * Math.PI * 440 * t))
        Dim wav24 = Analyzer.AnalyzeFile(wav24Path)
        Check(wav24.ErrorMessage = "" AndAlso Math.Abs(wav24.Tracks(0).PeakDb - (-12.04)) < 0.3,
              "24bit WAV解析", wav24.ErrorMessage)
        Dim wavFloatPath = Path.Combine(dirPath, "dummy-float.wav")
        WriteWavFloat(wavFloatPath, 48000, 1, 1.0, Function(t) 0.25 * Math.Sin(2 * Math.PI * 440 * t))
        Dim wavFloat = Analyzer.AnalyzeFile(wavFloatPath)
        Check(wavFloat.ErrorMessage = "" AndAlso Math.Abs(wavFloat.Tracks(0).PeakDb - (-12.04)) < 0.3,
              "float32 WAV解析", wavFloat.ErrorMessage)

        Check(Analyzer.GuessRoleFromTitle("Mic Track") = TrackRole.Mic, "役割推定(マイク)")
        Check(Analyzer.GuessRoleFromTitle("BGM") = TrackRole.Bgm, "役割推定(BGM)")
        Check(Analyzer.GuessRoleFromTitle("Game Audio") = TrackRole.Game, "役割推定(ゲーム)")
        Check(Analyzer.GuessRoleFromTitle("Track 1") = TrackRole.Unset, "役割推定不能は未設定")

        ' ffmpeg経路(導入済み環境ではWAVをffmpegでも解析して一致を見る)
        If FfmpegAnalyzer.FfmpegAvailable() Then
            Dim viaFfmpeg = Analyzer.AnalyzeFile(micPath, forceFfmpeg:=True)
            Check(viaFfmpeg.ErrorMessage = "" AndAlso viaFfmpeg.Tracks.Count = 1, "ffmpeg経路解析", viaFfmpeg.ErrorMessage)
            If viaFfmpeg.Tracks.Count = 1 Then
                Check(Math.Abs(viaFfmpeg.Tracks(0).RmsDb - mic.Tracks(0).RmsDb) < 0.5,
                      "ffmpeg経路と自前解析のRMS一致", viaFfmpeg.Tracks(0).RmsDb.ToString("0.00"))
            End If
        Else
            Check(FfmpegAnalyzer.InstallGuide.Contains("winget"), "ffmpeg未導入時の案内文")
        End If

        Dim missing = Analyzer.AnalyzeFile(Path.Combine(dirPath, "dummy-missing.mp4"))
        Check(missing.ErrorMessage <> "", "存在しないファイルはエラー表示")
    End Sub

    Private Function HashOf(path As String) As String
        Using sha = SHA256.Create()
            Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
                Return Convert.ToHexString(sha.ComputeHash(fs))
            End Using
        End Using
    End Function

    ' ---- ダミーWAV生成(テスト専用) ----
    Private Sub WriteWavHeader(bw As BinaryWriter, format As Short, channels As Short, sampleRate As Integer,
                               bits As Short, dataBytes As Integer)
        Dim bytesPerSample = bits \ 8
        bw.Write(Text.Encoding.ASCII.GetBytes("RIFF"))
        bw.Write(36 + dataBytes)
        bw.Write(Text.Encoding.ASCII.GetBytes("WAVE"))
        bw.Write(Text.Encoding.ASCII.GetBytes("fmt "))
        bw.Write(16)
        bw.Write(format)
        bw.Write(channels)
        bw.Write(sampleRate)
        bw.Write(sampleRate * channels * bytesPerSample)
        bw.Write(CShort(channels * bytesPerSample))
        bw.Write(bits)
        bw.Write(Text.Encoding.ASCII.GetBytes("data"))
        bw.Write(dataBytes)
    End Sub

    Private Sub WriteWav16(path As String, sampleRate As Integer, channels As Integer, seconds As Double,
                           sample As Func(Of Double, Double))
        Dim frames = CInt(sampleRate * seconds)
        Using fs As New FileStream(path, FileMode.Create, FileAccess.Write)
            Using bw As New BinaryWriter(fs)
                WriteWavHeader(bw, 1, CShort(channels), sampleRate, 16, frames * channels * 2)
                For i = 0 To frames - 1
                    Dim v = Math.Max(-1.0, Math.Min(1.0, sample(i / CDbl(sampleRate))))
                    For ch = 0 To channels - 1
                        bw.Write(CShort(Math.Round(v * 32767)))
                    Next
                Next
            End Using
        End Using
    End Sub

    Private Sub WriteWav24(path As String, sampleRate As Integer, channels As Integer, seconds As Double,
                           sample As Func(Of Double, Double))
        Dim frames = CInt(sampleRate * seconds)
        Using fs As New FileStream(path, FileMode.Create, FileAccess.Write)
            Using bw As New BinaryWriter(fs)
                WriteWavHeader(bw, 1, CShort(channels), sampleRate, 24, frames * channels * 3)
                For i = 0 To frames - 1
                    Dim v = Math.Max(-1.0, Math.Min(1.0, sample(i / CDbl(sampleRate))))
                    Dim n = CInt(Math.Round(v * 8388607))
                    If n < 0 Then n += &H1000000
                    For ch = 0 To channels - 1
                        bw.Write(CByte(n And &HFF))
                        bw.Write(CByte((n >> 8) And &HFF))
                        bw.Write(CByte((n >> 16) And &HFF))
                    Next
                Next
            End Using
        End Using
    End Sub

    Private Sub WriteWavFloat(path As String, sampleRate As Integer, channels As Integer, seconds As Double,
                              sample As Func(Of Double, Double))
        Dim frames = CInt(sampleRate * seconds)
        Using fs As New FileStream(path, FileMode.Create, FileAccess.Write)
            Using bw As New BinaryWriter(fs)
                WriteWavHeader(bw, 3, CShort(channels), sampleRate, 32, frames * channels * 4)
                For i = 0 To frames - 1
                    Dim v = CSng(sample(i / CDbl(sampleRate)))
                    For ch = 0 To channels - 1
                        bw.Write(v)
                    Next
                Next
            End Using
        End Using
    End Sub
End Module
