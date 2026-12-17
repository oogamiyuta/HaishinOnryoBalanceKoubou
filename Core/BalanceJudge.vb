Imports System.Collections.Generic

' バランス診断の中核: マイクを基準に、ゲーム/BGMとの相対差(dB)が目標範囲に
' 収まっているかと、音割れ(クリッピング)の有無を判定して調整アドバイスを出す。
' 目標差は配信の一般的な目安(ゲームは声より6〜12dB下、BGMは14〜24dB下)。
Public Module BalanceJudge
    Public Const GameTargetLow As Double = 6
    Public Const GameTargetHigh As Double = 12
    Public Const BgmTargetLow As Double = 14
    Public Const BgmTargetHigh As Double = 24
    Private Const CautionMarginDb As Double = 3

    Public Function TargetFor(role As TrackRole, ByRef low As Double, ByRef high As Double) As Boolean
        Select Case role
            Case TrackRole.Game
                low = GameTargetLow : high = GameTargetHigh : Return True
            Case TrackRole.Bgm
                low = BgmTargetLow : high = BgmTargetHigh : Return True
            Case Else
                low = 0 : high = 0 : Return False
        End Select
    End Function

    Public Function JudgeDiff(diffDb As Double, low As Double, high As Double) As Verdict
        If diffDb >= low AndAlso diffDb <= high Then Return Verdict.Good
        If diffDb >= low - CautionMarginDb AndAlso diffDb <= high + CautionMarginDb Then Return Verdict.Caution
        Return Verdict.Bad
    End Function

    Public Function ClipVerdict(track As TrackStats) As Verdict
        If track.ClipPercent >= 0.05 OrElse track.ClipSegments.Count >= 20 Then Return Verdict.Bad
        If track.ClipSamples > 0 Then Return Verdict.Caution
        If track.PeakDb > -0.3 Then Return Verdict.Caution
        Return Verdict.Good
    End Function

    Public Function ClipAdvice(track As TrackStats) As String
        Dim v = ClipVerdict(track)
        Dim name = RoleText.RoleName(track.Role) & "(" & track.DisplayName & ")"
        Select Case v
            Case Verdict.Bad
                Return "× " & name & ": 音割れが" & track.ClipSegments.Count.ToString() & "区間(" &
                       track.ClipPercent.ToString("0.00") & "%)あります。入力ゲインを3〜6dB下げ、リミッターの導入も検討してください。"
            Case Verdict.Caution
                If track.ClipSamples > 0 Then
                    Return "△ " & name & ": わずかに音割れがあります(" & track.ClipSegments.Count.ToString() &
                           "区間)。入力ゲインを1〜2dB下げると余裕ができます。"
                End If
                Return "△ " & name & ": 最大音量が" & RoleText.FmtDb(track.PeakDb) &
                       "で上限に近いです。入力ゲインを1〜2dB下げると安心です。"
            Case Else
                Return "○ " & name & ": 音割れはありません(最大 " & RoleText.FmtDb(track.PeakDb) & ")。"
        End Select
    End Function

    Public Function Judge(tracks As List(Of TrackStats)) As BalanceReport
        Dim report As New BalanceReport
        Dim mic As TrackStats = Nothing
        For Each t In tracks
            If t.Role = TrackRole.Mic Then
                mic = t
                Exit For
            End If
        Next
        If mic IsNot Nothing Then
            report.HasMic = True
            report.MicTrackName = mic.DisplayName
            report.MicRmsDb = mic.RmsDb
            If mic.RmsDb <= -40 Then
                report.OverallAdvice.Add("マイクの平均音量が" & RoleText.FmtDb(mic.RmsDb) &
                    "とかなり小さいです。まずマイクゲインを上げて、平均が-24〜-16dB程度になるよう調整してください。")
            ElseIf mic.RmsDb >= -10 Then
                report.OverallAdvice.Add("マイクの平均音量が" & RoleText.FmtDb(mic.RmsDb) &
                    "と大きめです。音割れしやすいので、平均が-24〜-16dB程度になるようゲインを下げてください。")
            End If
        Else
            report.OverallAdvice.Add("マイク役割のトラックが未設定です。各トラックに役割(マイク/ゲーム/BGM)を付けるとバランス判定ができます。")
        End If

        For Each t In tracks
            report.ClipVerdicts.Add(ClipAdvice(t))
            If mic Is Nothing OrElse t Is mic Then Continue For
            Dim low As Double, high As Double
            Dim item As New BalanceItem With {
                .Role = t.Role, .TrackName = t.DisplayName,
                .DiffDb = mic.RmsDb - t.RmsDb,
                .HasTarget = TargetFor(t.Role, low, high),
                .TargetLowDb = low, .TargetHighDb = high}
            If item.HasTarget Then
                item.Judge = JudgeDiff(item.DiffDb, low, high)
                item.Advice = BuildAdvice(t, item)
                If item.Judge <> Verdict.Good Then report.OverallAdvice.Add(item.Advice)
            Else
                item.Advice = RoleText.RoleName(t.Role) & "(" & t.DisplayName & ")はマイクより" &
                              item.DiffDb.ToString("0.0") & "dB小さいです(目標差の設定なし)。"
            End If
            report.Items.Add(item)
        Next
        If report.OverallAdvice.Count = 0 Then
            report.OverallAdvice.Add("バランスは目標範囲内です。今の設定を維持してください。")
        End If
        Return report
    End Function

    Private Function BuildAdvice(track As TrackStats, item As BalanceItem) As String
        Dim roleName = RoleText.RoleName(track.Role)
        Dim diffText = item.DiffDb.ToString("0.0")
        Dim targetText = item.TargetLowDb.ToString("0") & "〜" & item.TargetHighDb.ToString("0") & "dB"
        Select Case item.Judge
            Case Verdict.Good
                Return "○ " & roleName & "はマイクより" & diffText & "dB小さく、目標(" & targetText & ")の範囲内です。"
            Case Else
                Dim mark = RoleText.VerdictMark(item.Judge)
                If item.DiffDb < item.TargetLowDb Then
                    Dim downLow = item.TargetLowDb - item.DiffDb
                    Dim downHigh = item.TargetHighDb - item.DiffDb
                    Return mark & " " & roleName & "が大きすぎます(マイクとの差" & diffText & "dB、目標" & targetText &
                           ")。" & roleName & "を約" & downLow.ToString("0") & "〜" & downHigh.ToString("0") &
                           "dB下げてください。声が埋もれている可能性があります。"
                Else
                    Dim upLow = item.DiffDb - item.TargetHighDb
                    Dim upHigh = item.DiffDb - item.TargetLowDb
                    Return mark & " " & roleName & "が小さすぎます(マイクとの差" & diffText & "dB、目標" & targetText &
                           ")。" & roleName & "を約" & upLow.ToString("0") & "〜" & upHigh.ToString("0") &
                           "dB上げてください。"
                End If
        End Select
    End Function
End Module
