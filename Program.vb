Imports System.Windows.Forms

Public Module Program
    ' 通常起動: GUI(無料版)
    ' --selftest [出力フォルダ]: 自動検証(0=全合格)
    ' --demo <ファイル>: 指定ファイルを開いて診断済みで表示(画面確認用)
    <STAThread>
    Public Function Main(args As String()) As Integer
        Dim selfTestDir As String = Nothing
        Dim demoFile As String = Nothing
        Dim i = 0
        While i < args.Length
            Select Case args(i).ToLowerInvariant()
                Case "--selftest"
                    selfTestDir = If(i + 1 < args.Length AndAlso Not args(i + 1).StartsWith("--"), args(i + 1), "selftest-output")
                    i += 1
                Case "--demo"
                    If i + 1 < args.Length Then demoFile = args(i + 1)
                    i += 1
            End Select
            i += 1
        End While
        If selfTestDir IsNot Nothing Then Return SelfTestRunner.Run(selfTestDir)
        Application.SetHighDpiMode(HighDpiMode.SystemAware)
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        AddHandler Application.ThreadException, Sub(sender, e) HandleCrash(e.Exception)
        AddHandler AppDomain.CurrentDomain.UnhandledException,
            Sub(sender, e) HandleCrash(TryCast(e.ExceptionObject, Exception))
        Application.Run(New MainForm(demoFile))
        Return 0
    End Function

    Private Sub HandleCrash(ex As Exception)
        If ex Is Nothing Then Return
        Dim logPath = Diagnostics.SaveCrashLog(ex)
        MessageBox.Show("予期しないエラーが発生しました。" & vbLf & ex.Message & vbLf & vbLf &
                        "クラッシュログ: " & If(String.IsNullOrEmpty(logPath), "(保存できませんでした)", logPath),
                        "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error)
    End Sub
End Module
