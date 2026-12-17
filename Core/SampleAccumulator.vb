Imports System.Collections.Generic

' サンプル列から平均(RMS)/最大(ピーク)/音割れ区間/無音割合/5秒区間推移を集計する。
' 録画ファイルは読み取り専用で扱い、ここでは一切書き換えない。
Public Class SampleAccumulator
    Public Const ClipThreshold As Double = 0.999
    Public Const SilenceThreshold As Double = 0.001 ' -60 dBFS
    Public Const WindowSec As Double = 5.0
    Private Const ClipMergeGapSec As Double = 0.25

    Private ReadOnly _channels As Integer
    Private ReadOnly _sampleRate As Integer
    Private _sumSquares As Double
    Private _peak As Double
    Private _clipSamples As Long
    Private _totalSamples As Long
    Private _frames As Long
    Private _silentFrames As Long
    Private ReadOnly _segments As New List(Of ClipSegment)
    Private _openSegmentStart As Double = -1
    Private _lastClipSec As Double = -1

    Private Class WindowAcc
        Public SumSquares As Double
        Public Count As Long
        Public Peak As Double
        Public Clip As Long
    End Class
    Private ReadOnly _windows As New List(Of WindowAcc)

    Public Sub New(channels As Integer, sampleRate As Integer)
        _channels = Math.Max(1, channels)
        _sampleRate = Math.Max(1, sampleRate)
    End Sub

    ' インターリーブ済みサンプル(フレーム×チャンネル)を流し込む。
    Public Sub AddInterleaved(values As Double(), count As Integer)
        Dim i = 0
        While i + _channels <= count
            Dim framePeak = 0.0
            Dim frameClip = False
            For ch = 0 To _channels - 1
                Dim v = values(i + ch)
                Dim a = Math.Abs(v)
                _sumSquares += v * v
                If a > _peak Then _peak = a
                If a > framePeak Then framePeak = a
                If a >= ClipThreshold Then
                    _clipSamples += 1
                    frameClip = True
                End If
                _totalSamples += 1
                Dim w = WindowFor(_frames)
                w.SumSquares += v * v
                w.Count += 1
                If a > w.Peak Then w.Peak = a
                If a >= ClipThreshold Then w.Clip += 1
            Next
            If framePeak < SilenceThreshold Then _silentFrames += 1
            If frameClip Then
                Dim t = _frames / CDbl(_sampleRate)
                If _openSegmentStart < 0 Then
                    _openSegmentStart = t
                ElseIf t - _lastClipSec > ClipMergeGapSec Then
                    CloseSegment(_lastClipSec)
                    _openSegmentStart = t
                End If
                _lastClipSec = t
            End If
            _frames += 1
            i += _channels
        End While
    End Sub

    Private Function WindowFor(frame As Long) As WindowAcc
        Dim idx = CInt(frame \ CLng(WindowSec * _sampleRate))
        While _windows.Count <= idx
            _windows.Add(New WindowAcc())
        End While
        Return _windows(idx)
    End Function

    Private Sub CloseSegment(endSec As Double)
        If _openSegmentStart < 0 Then Return
        _segments.Add(New ClipSegment With {.StartSec = _openSegmentStart, .EndSec = Math.Max(endSec, _openSegmentStart)})
        _openSegmentStart = -1
    End Sub

    Public Sub FillTrack(track As TrackStats)
        If _openSegmentStart >= 0 Then CloseSegment(_lastClipSec)
        track.Channels = _channels
        track.SampleRate = _sampleRate
        track.DurationSec = _frames / CDbl(_sampleRate)
        track.RmsDb = If(_totalSamples > 0 AndAlso _sumSquares > 0,
                         Math.Max(-120, 10 * Math.Log10(_sumSquares / _totalSamples)), -120)
        track.PeakDb = If(_peak > 0, Math.Max(-120, 20 * Math.Log10(_peak)), -120)
        track.ClipSamples = _clipSamples
        track.TotalSamples = _totalSamples
        track.SilencePercent = If(_frames > 0, _silentFrames * 100.0 / _frames, 0)
        track.ClipSegments = New List(Of ClipSegment)(_segments)
        track.Windows = New List(Of WindowStats)
        For idx = 0 To _windows.Count - 1
            Dim w = _windows(idx)
            track.Windows.Add(New WindowStats With {
                .StartSec = idx * WindowSec,
                .RmsDb = If(w.Count > 0 AndAlso w.SumSquares > 0, Math.Max(-120, 10 * Math.Log10(w.SumSquares / w.Count)), -120),
                .PeakDb = If(w.Peak > 0, Math.Max(-120, 20 * Math.Log10(w.Peak)), -120),
                .ClipSamples = w.Clip})
        Next
    End Sub
End Class
