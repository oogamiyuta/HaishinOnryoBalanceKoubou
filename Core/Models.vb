Imports System.Collections.Generic

' 配信音量バランス点検工房 共通モデル
' トラック間の相対音量差(バランス)と音割れ(クリッピング)診断が中心。
' トラック本数や無音の有無だけを見る点検とは切り口が異なる。

Public Enum TrackRole
    Unset = 0
    Mic = 1
    Game = 2
    Bgm = 3
    Other = 4
End Enum

Public Enum Verdict
    None = 0
    Good = 1
    Caution = 2
    Bad = 3
End Enum

Public Class ClipSegment
    Public Property StartSec As Double
    Public Property EndSec As Double
    Public ReadOnly Property DurationSec As Double
        Get
            Return Math.Max(0, EndSec - StartSec)
        End Get
    End Property
End Class

' 区間別(5秒ごと)の推移データ。有料版の推移表示・詳細アドバイスで使う。
Public Class WindowStats
    Public Property StartSec As Double
    Public Property RmsDb As Double = -120
    Public Property PeakDb As Double = -120
    Public Property ClipSamples As Long
End Class

Public Class TrackStats
    Public Property StreamIndex As Integer
    Public Property Title As String = ""
    Public Property Codec As String = ""
    Public Property Channels As Integer
    Public Property SampleRate As Integer
    Public Property DurationSec As Double
    ' 平均音量(RMS, dBFS)。無音は -120 を下限とする。
    Public Property RmsDb As Double = -120
    ' 最大音量(ピーク, dBFS)
    Public Property PeakDb As Double = -120
    Public Property ClipSamples As Long
    Public Property TotalSamples As Long
    Public Property SilencePercent As Double
    Public Property Role As TrackRole = TrackRole.Unset
    Public Property ClipSegments As New List(Of ClipSegment)
    Public Property Windows As New List(Of WindowStats)

    Public ReadOnly Property ClipPercent As Double
        Get
            If TotalSamples <= 0 Then Return 0
            Return ClipSamples * 100.0 / TotalSamples
        End Get
    End Property

    Public ReadOnly Property DisplayName As String
        Get
            If String.IsNullOrWhiteSpace(Title) Then Return "トラック" & (StreamIndex + 1).ToString()
            Return Title
        End Get
    End Property
End Class

Public Class FileAnalysis
    Public Property FilePath As String = ""
    Public Property FileName As String = ""
    Public Property Tracks As New List(Of TrackStats)
    Public Property UsedFfmpeg As Boolean
    Public Property ErrorMessage As String = ""
End Class

Public Class BalanceItem
    Public Property Role As TrackRole
    Public Property TrackName As String = ""
    ' マイク平均 - 相手平均 (dB)。プラスほど相手が小さい。
    Public Property DiffDb As Double
    Public Property TargetLowDb As Double
    Public Property TargetHighDb As Double
    Public Property HasTarget As Boolean
    Public Property Judge As Verdict = Verdict.None
    Public Property Advice As String = ""
End Class

Public Class BalanceReport
    Public Property MicTrackName As String = ""
    Public Property MicRmsDb As Double = -120
    Public Property HasMic As Boolean
    Public Property Items As New List(Of BalanceItem)
    Public Property ClipVerdicts As New List(Of String)
    Public Property OverallAdvice As New List(Of String)
End Class

Public Module RoleText
    Public Function RoleName(role As TrackRole) As String
        Select Case role
            Case TrackRole.Mic : Return "マイク"
            Case TrackRole.Game : Return "ゲーム"
            Case TrackRole.Bgm : Return "BGM"
            Case TrackRole.Other : Return "その他"
            Case Else : Return "未設定"
        End Select
    End Function

    Public Function ParseRole(text As String) As TrackRole
        Select Case If(text, "").Trim()
            Case "マイク" : Return TrackRole.Mic
            Case "ゲーム" : Return TrackRole.Game
            Case "BGM" : Return TrackRole.Bgm
            Case "その他" : Return TrackRole.Other
            Case Else : Return TrackRole.Unset
        End Select
    End Function

    Public Function VerdictMark(v As Verdict) As String
        Select Case v
            Case Verdict.Good : Return "○"
            Case Verdict.Caution : Return "△"
            Case Verdict.Bad : Return "×"
            Case Else : Return "－"
        End Select
    End Function

    Public Function FmtDb(db As Double) As String
        If db <= -119.5 Then Return "-∞"
        Return db.ToString("0.0") & " dB"
    End Function

    Public Function FmtTime(sec As Double) As String
        If sec < 0 Then sec = 0
        Dim total = CInt(Math.Floor(sec))
        Dim h = total \ 3600
        Dim m = (total Mod 3600) \ 60
        Dim s = total Mod 60
        If h > 0 Then Return h.ToString() & ":" & m.ToString("00") & ":" & s.ToString("00")
        Return m.ToString() & ":" & s.ToString("00")
    End Function
End Module
