Imports System.Collections.Generic
Imports System.IO

' 診断の入口。WAVは自前解析、それ以外は導入済みffmpeg/ffprobeで全音声トラックを解析する。
' 対象ファイルは読み取り専用で開き、変更・移動・削除は一切しない。
Public Module Analyzer
    Public ReadOnly MediaExtensions As String() = {
        ".mp4", ".mkv", ".mov", ".webm", ".ts", ".m2ts", ".avi", ".flv",
        ".wav", ".wave", ".mp3", ".m4a", ".aac", ".flac", ".ogg", ".opus"}

    Public Function IsMediaFile(path As String) As Boolean
        Dim ext = IO.Path.GetExtension(path)
        For Each e In MediaExtensions
            If String.Equals(ext, e, StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Return False
    End Function

    Public Function AnalyzeFile(path As String, Optional forceFfmpeg As Boolean = False) As FileAnalysis
        Dim result As New FileAnalysis With {
            .FilePath = path,
            .FileName = IO.Path.GetFileName(path)}
        If Not File.Exists(path) Then
            result.ErrorMessage = "ファイルが見つかりません。"
            Return result
        End If
        Try
            If WavAnalyzer.IsWavFile(path) AndAlso Not forceFfmpeg Then
                result.Tracks.Add(WavAnalyzer.AnalyzeWav(path))
                result.UsedFfmpeg = False
            Else
                result.Tracks = FfmpegAnalyzer.AnalyzeWithFfmpeg(path)
                result.UsedFfmpeg = True
            End If
            For Each t In result.Tracks
                If t.Role = TrackRole.Unset Then t.Role = GuessRoleFromTitle(t.Title)
            Next
        Catch ex As Exception
            result.ErrorMessage = ex.Message
        End Try
        Return result
    End Function

    ' トラック名から役割を推定する。推定できない場合は未設定のまま(勝手に決めない)。
    Public Function GuessRoleFromTitle(title As String) As TrackRole
        If String.IsNullOrWhiteSpace(title) Then Return TrackRole.Unset
        Dim s = title.ToLowerInvariant()
        If s.Contains("mic") OrElse s.Contains("マイク") OrElse s.Contains("voice") OrElse s.Contains("声") Then
            Return TrackRole.Mic
        End If
        If s.Contains("bgm") OrElse s.Contains("music") OrElse s.Contains("音楽") Then
            Return TrackRole.Bgm
        End If
        If s.Contains("game") OrElse s.Contains("ゲーム") OrElse s.Contains("desktop") OrElse s.Contains("デスクトップ") Then
            Return TrackRole.Game
        End If
        Return TrackRole.Unset
    End Function
End Module
