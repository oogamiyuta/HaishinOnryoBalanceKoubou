Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Text.Json
Imports System.Threading.Tasks

' ffmpeg/ffprobeは同梱しない。一般配布ビルドがGPL構成で有料版EULAと衝突するため、
' 導入済みのffmpeg/ffprobeを検出して使う設計にしている(THIRD-PARTY-NOTICES.md参照)。
Public Module FfmpegAnalyzer
    Public Function FindTool(name As String) As String
        Dim exeName = name & ".exe"
        Dim candidates As New List(Of String)
        candidates.Add(Path.Combine(AppContext.BaseDirectory, exeName))
        Dim pathEnv = Environment.GetEnvironmentVariable("PATH")
        If Not String.IsNullOrEmpty(pathEnv) Then
            For Each dirPath In pathEnv.Split(";"c)
                If Not String.IsNullOrWhiteSpace(dirPath) Then
                    candidates.Add(Path.Combine(dirPath.Trim(), exeName))
                End If
            Next
        End If
        Dim localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        If Not String.IsNullOrEmpty(localApp) Then
            candidates.Add(Path.Combine(localApp, "Microsoft", "WinGet", "Links", exeName))
        End If
        For Each c In candidates
            Try
                If File.Exists(c) Then Return c
            Catch
                ' 読めない候補は飛ばす
            End Try
        Next
        Return Nothing
    End Function

    Public Function FfmpegAvailable() As Boolean
        Return FindTool("ffmpeg") IsNot Nothing AndAlso FindTool("ffprobe") IsNot Nothing
    End Function

    Public Const InstallGuide As String =
        "mp4/mkv等の録画ファイルの診断にはffmpeg/ffprobeが必要です(同梱していません)。" & vbLf &
        "PowerShellで「winget install Gyan.FFmpeg」を実行するか、ffmpeg公式サイトから導入してPATHを通してください。" & vbLf &
        "WAVファイルはffmpegなしでも診断できます。"

    Private Class StreamInfo
        Public Index As Integer
        Public Codec As String = ""
        Public Channels As Integer = 2
        Public SampleRate As Integer = 48000
        Public Title As String = ""
    End Class

    Public Function AnalyzeWithFfmpeg(path As String) As List(Of TrackStats)
        Dim ffmpeg = FindTool("ffmpeg")
        Dim ffprobe = FindTool("ffprobe")
        If ffmpeg Is Nothing OrElse ffprobe Is Nothing Then
            Throw New InvalidOperationException(InstallGuide)
        End If
        Dim streams = ProbeAudioStreams(ffprobe, path)
        If streams.Count = 0 Then
            Throw New InvalidDataException("音声トラックが見つかりませんでした。")
        End If
        Dim result As New List(Of TrackStats)
        For Each s In streams
            result.Add(DecodeTrack(ffmpeg, path, s))
        Next
        Return result
    End Function

    Private Function ProbeAudioStreams(ffprobe As String, path As String) As List(Of StreamInfo)
        Dim psi As New ProcessStartInfo With {
            .FileName = ffprobe,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .UseShellExecute = False,
            .CreateNoWindow = True}
        psi.ArgumentList.Add("-v") : psi.ArgumentList.Add("error")
        psi.ArgumentList.Add("-show_streams")
        psi.ArgumentList.Add("-of") : psi.ArgumentList.Add("json")
        psi.ArgumentList.Add(path)
        Dim json As String
        Using proc = Process.Start(psi)
            json = proc.StandardOutput.ReadToEnd()
            proc.WaitForExit()
            If proc.ExitCode <> 0 Then
                Throw New InvalidDataException("ffprobeでファイルを読み取れませんでした。対応形式か確認してください。")
            End If
        End Using
        Dim list As New List(Of StreamInfo)
        Using doc = JsonDocument.Parse(json)
            Dim streamsEl As JsonElement
            If Not doc.RootElement.TryGetProperty("streams", streamsEl) Then Return list
            For Each st In streamsEl.EnumerateArray()
                Dim typeEl As JsonElement
                If Not st.TryGetProperty("codec_type", typeEl) OrElse typeEl.GetString() <> "audio" Then Continue For
                Dim info As New StreamInfo
                Dim el As JsonElement
                If st.TryGetProperty("index", el) Then info.Index = el.GetInt32()
                If st.TryGetProperty("codec_name", el) Then info.Codec = el.GetString()
                If st.TryGetProperty("channels", el) Then info.Channels = Math.Max(1, el.GetInt32())
                If st.TryGetProperty("sample_rate", el) Then
                    Dim sr As Integer
                    If Integer.TryParse(el.GetString(), sr) AndAlso sr > 0 Then info.SampleRate = sr
                End If
                Dim tagsEl As JsonElement
                If st.TryGetProperty("tags", tagsEl) AndAlso tagsEl.TryGetProperty("title", el) Then
                    info.Title = el.GetString()
                End If
                list.Add(info)
            Next
        End Using
        Return list
    End Function

    Private Function DecodeTrack(ffmpeg As String, path As String, s As StreamInfo) As TrackStats
        Dim psi As New ProcessStartInfo With {
            .FileName = ffmpeg,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .UseShellExecute = False,
            .CreateNoWindow = True}
        psi.ArgumentList.Add("-v") : psi.ArgumentList.Add("error")
        psi.ArgumentList.Add("-i") : psi.ArgumentList.Add(path)
        psi.ArgumentList.Add("-map") : psi.ArgumentList.Add("0:" & s.Index.ToString())
        psi.ArgumentList.Add("-f") : psi.ArgumentList.Add("f32le")
        psi.ArgumentList.Add("-acodec") : psi.ArgumentList.Add("pcm_f32le")
        psi.ArgumentList.Add("-")
        Dim track As New TrackStats With {
            .StreamIndex = s.Index, .Title = s.Title, .Codec = s.Codec}
        Dim acc As New SampleAccumulator(s.Channels, s.SampleRate)
        Using proc = Process.Start(psi)
            Dim errTask = Task.Run(Function() proc.StandardError.ReadToEnd())
            Dim stream = proc.StandardOutput.BaseStream
            Dim byteBuffer(262143) As Byte
            Dim values(65535) As Double
            Dim carry As New List(Of Byte)
            Dim read As Integer
            Do
                read = stream.Read(byteBuffer, 0, byteBuffer.Length)
                If read <= 0 Then Exit Do
                Dim total = carry.Count + read
                Dim usable = total - (total Mod 4)
                Dim merged(usable - 1) As Byte
                If carry.Count > 0 Then carry.CopyTo(merged, 0)
                Array.Copy(byteBuffer, 0, merged, carry.Count, usable - carry.Count)
                carry.Clear()
                For i = usable To total - 1
                    carry.Add(byteBuffer(i - (total - read)))
                Next
                Dim samples = usable \ 4
                If values.Length < samples Then ReDim values(samples - 1)
                For i = 0 To samples - 1
                    values(i) = BitConverter.ToSingle(merged, i * 4)
                Next
                acc.AddInterleaved(values, samples)
            Loop
            proc.WaitForExit()
            Dim errText = errTask.Result
            If proc.ExitCode <> 0 Then
                Throw New InvalidDataException("ffmpegでのデコードに失敗しました。" &
                    If(String.IsNullOrWhiteSpace(errText), "", " (" & errText.Trim().Split(vbLf(0))(0).Trim() & ")"))
            End If
        End Using
        acc.FillTrack(track)
        Return track
    End Function
End Module
