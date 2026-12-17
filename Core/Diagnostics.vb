Imports System.IO

Public Module Diagnostics
    Public Function SaveCrashLog(ex As Exception) As String
        Try
            Dim dirPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "HaishinOnryoBalanceKoubou")
            Directory.CreateDirectory(dirPath)
            Dim logPath = Path.Combine(dirPath, "crash-" & DateTime.Now.ToString("yyyyMMdd-HHmmss") & ".log")
            File.WriteAllText(logPath, ex.ToString(), New Text.UTF8Encoding(False))
            Return logPath
        Catch
            Return ""
        End Try
    End Function
End Module
