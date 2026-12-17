Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Threading.Tasks
Imports System.Windows.Forms

' 無料版: 単一ファイルのトラック別音量測定+バランス判定+音割れ検出(画面表示)
Public Class MainForm
Inherits Form

Private ReadOnly _fileBox As New TextBox()
Private ReadOnly _statusLabel As New Label()
Private ReadOnly _grid As New DataGridView()
Private ReadOnly _reportBox As New TextBox()
Private ReadOnly _clipBox As New TextBox()
Private ReadOnly _analyzeButton As New Button()
Private _analysis As FileAnalysis
Private _currentPath As String = ""
Private _demoMode As Boolean

Public Sub New(Optional demoFile As String = Nothing)
Text = Edition.AppName & " (" & Edition.EditionName & ")"
Width = 1080
Height = 760
MinimumSize = New Size(900, 620)
Font = New Font("Yu Gothic UI", 10)
AllowDrop = True
AddHandler DragEnter, AddressOf HandleDragEnter
AddHandler DragDrop, AddressOf HandleDragDrop

Dim topPanel As New Panel With {.Dock = DockStyle.Top,.Height = 92}
Dim fileLabel As New Label With {
.Text = "録画ファイル(mp4/mkv/wav等、ドラッグ&ドロップ可。読み取り専用で診断します):",
.Location = New Point(12, 8),.AutoSize = True}
_fileBox.Location = New Point(12, 32)
_fileBox.Width = 800
_fileBox.Anchor = AnchorStyles.Top Or AnchorStyles.Left Or AnchorStyles.Right
Dim browseButton As New Button With {.Text = "参照...",.Location = New Point(822, 30),.Width = 90}
browseButton.Anchor = AnchorStyles.Top Or AnchorStyles.Right
AddHandler browseButton.Click, AddressOf OnBrowse
_analyzeButton.Text = "診断する"
_analyzeButton.Location = New Point(922, 30)
_analyzeButton.Width = 120
_analyzeButton.Height = 32
_analyzeButton.Anchor = AnchorStyles.Top Or AnchorStyles.Right
AddHandler _analyzeButton.Click, AddressOf OnAnalyze
_statusLabel.Location = New Point(12, 66)
_statusLabel.AutoSize = True
topPanel.Controls.AddRange(New Control() {fileLabel, _fileBox, browseButton, _analyzeButton, _statusLabel})

SetupGrid()

Dim bottomPanel As New Panel With {.Dock = DockStyle.Bottom,.Height = 250}
Dim reportLabel As New Label With {.Text = "バランス判定と調整アドバイス:",.Location = New Point(12, 4),.AutoSize = True}
_reportBox.Location = New Point(12, 28)
_reportBox.Size = New Size(620, 210)
_reportBox.Multiline = True
_reportBox.ReadOnly = True
_reportBox.ScrollBars = ScrollBars.Vertical
_reportBox.Anchor = AnchorStyles.Top Or AnchorStyles.Bottom Or AnchorStyles.Left Or AnchorStyles.Right
Dim clipLabel As New Label With {.Text = "音割れ区間:",.Location = New Point(648, 4),.AutoSize = True}
clipLabel.Anchor = AnchorStyles.Top Or AnchorStyles.Right
_clipBox.Location = New Point(648, 28)
_clipBox.Size = New Size(400, 210)
_clipBox.Multiline = True
_clipBox.ReadOnly = True
_clipBox.ScrollBars = ScrollBars.Vertical
_clipBox.Anchor = AnchorStyles.Top Or AnchorStyles.Bottom Or AnchorStyles.Right
bottomPanel.Controls.AddRange(New Control() {reportLabel, _reportBox, clipLabel, _clipBox})

Controls.Add(_grid)
Controls.Add(bottomPanel)
Controls.Add(topPanel)

UpdateFfmpegStatus()
If Not String.IsNullOrEmpty(demoFile) Then
_demoMode = True
_currentPath = demoFile
_fileBox.Text = Path.GetFileName(demoFile)
AddHandler Shown, Sub(sender, e) StartAnalyze()
End If
End Sub

Private Sub SetupGrid()
_grid.Dock = DockStyle.Fill
_grid.AllowUserToAddRows = False
_grid.AllowUserToDeleteRows = False
_grid.RowHeadersVisible = False
_grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
_grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect
Dim roleCol As New DataGridViewComboBoxColumn With {
.Name = "Role",.HeaderText = "役割",.FillWeight = 90}
roleCol.Items.AddRange(New Object() {"未設定", "マイク", "ゲーム", "BGM", "その他"})
_grid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Track",.HeaderText = "トラック",.ReadOnly = True,.FillWeight = 130})
_grid.Columns.Add(roleCol)
_grid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Rms",.HeaderText = "平均音量(RMS)",.ReadOnly = True,.FillWeight = 110})
_grid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Peak",.HeaderText = "最大音量",.ReadOnly = True,.FillWeight = 100})
_grid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Diff",.HeaderText = "マイクとの差",.ReadOnly = True,.FillWeight = 110})
_grid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Judge",.HeaderText = "判定",.ReadOnly = True,.FillWeight = 60})
_grid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Clip",.HeaderText = "音割れ",.ReadOnly = True,.FillWeight = 120})
_grid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Silence",.HeaderText = "無音割合",.ReadOnly = True,.FillWeight = 80})
_grid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Length",.HeaderText = "長さ",.ReadOnly = True,.FillWeight = 80})
_grid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = "Codec",.HeaderText = "コーデック",.ReadOnly = True,.FillWeight = 90})
AddHandler _grid.CellValueChanged, AddressOf OnRoleChanged
AddHandler _grid.CurrentCellDirtyStateChanged, Sub(sender, e)
If _grid.IsCurrentCellDirty Then _grid.CommitEdit(DataGridViewDataErrorContexts.Commit)
End Sub
End Sub

Private Sub UpdateFfmpegStatus()
If FfmpegAnalyzer.FfmpegAvailable() Then
_statusLabel.Text = "ffmpeg/ffprobe: 検出済み(mp4/mkv等の複数トラック診断が使えます)"
_statusLabel.ForeColor = Color.DarkGreen
Else
_statusLabel.Text = "ffmpeg/ffprobe: 未検出(WAVのみ診断可)。mp4/mkv等には導入が必要です: winget install Gyan.FFmpeg"
_statusLabel.ForeColor = Color.DarkRed
End If
End Sub

Private Sub HandleDragEnter(sender As Object, e As DragEventArgs)
If e.Data.GetDataPresent(DataFormats.FileDrop) Then e.Effect = DragDropEffects.Copy
End Sub

Private Sub HandleDragDrop(sender As Object, e As DragEventArgs)
Dim files = TryCast(e.Data.GetData(DataFormats.FileDrop), String())
If files IsNot Nothing AndAlso files.Length > 0 Then
_demoMode = False
_currentPath = files(0)
_fileBox.Text = files(0)
StartAnalyze()
End If
End Sub

Private Sub OnBrowse(sender As Object, e As EventArgs)
Using dlg As New OpenFileDialog()
dlg.Title = "録画ファイルを選ぶ"
dlg.Filter = "録画・音声ファイル|*.mp4;*.mkv;*.mov;*.webm;*.ts;*.wav;*.mp3;*.m4a;*.aac;*.flac;*.ogg|すべてのファイル|*.*"
If dlg.ShowDialog(Me) = DialogResult.OK Then
_demoMode = False
_currentPath = dlg.FileName
_fileBox.Text = dlg.FileName
End If
End Using
End Sub

Private Sub OnAnalyze(sender As Object, e As EventArgs)
If Not _demoMode Then _currentPath = _fileBox.Text.Trim()
StartAnalyze()
End Sub

Private Async Sub StartAnalyze()
If String.IsNullOrWhiteSpace(_currentPath) Then
MessageBox.Show("録画ファイルを選んでください。", Edition.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information)
Return
End If
_analyzeButton.Enabled = False
_statusLabel.Text = "診断中です(大きなファイルは時間がかかります)..."
_statusLabel.ForeColor = Color.Black
Dim path = _currentPath
_analysis = Await Task.Run(Function() Analyzer.AnalyzeFile(path))
_analyzeButton.Enabled = True
UpdateFfmpegStatus()
If Not String.IsNullOrEmpty(_analysis.ErrorMessage) Then
_reportBox.Text = "診断できませんでした。" & vbCrLf & _analysis.ErrorMessage
_grid.Rows.Clear()
_clipBox.Text = ""
Return
End If
' 役割が未設定のトラックだけ、並び順で初期候補を入れる(画面で変更可能)
Dim defaults = {TrackRole.Mic, TrackRole.Game, TrackRole.Bgm}
For i = 0 To _analysis.Tracks.Count - 1
If _analysis.Tracks(i).Role = TrackRole.Unset AndAlso i < defaults.Length Then
_analysis.Tracks(i).Role = defaults(i)
End If
Next
RefreshGrid()
End Sub

Private Sub OnRoleChanged(sender As Object, e As DataGridViewCellEventArgs)
If _analysis Is Nothing OrElse e.RowIndex < 0 Then Return
If _grid.Columns(e.ColumnIndex).Name <> "Role" Then Return
Dim value = _grid.Rows(e.RowIndex).Cells("Role").Value
_analysis.Tracks(e.RowIndex).Role = RoleText.ParseRole(If(value Is Nothing, "", value.ToString()))
RefreshGrid()
End Sub

Private Sub RefreshGrid()
If _analysis Is Nothing Then Return
Dim report = BalanceJudge.Judge(_analysis.Tracks)
_grid.Rows.Clear()
For Each t In _analysis.Tracks
Dim diffText = "－"
Dim judgeText = "－"
If report.HasMic AndAlso t.Role <> TrackRole.Mic Then
diffText = (report.MicRmsDb - t.RmsDb).ToString("0.0") & " dB"
End If
For Each item In report.Items
If item.TrackName = t.DisplayName AndAlso item.Role = t.Role Then
judgeText = RoleText.VerdictMark(item.Judge)
End If
Next
Dim clipText = RoleText.VerdictMark(BalanceJudge.ClipVerdict(t)) & " " &
t.ClipSegments.Count.ToString() & "区間(" & t.ClipPercent.ToString("0.00") & "%)"
_grid.Rows.Add(t.DisplayName, RoleText.RoleName(t.Role), RoleText.FmtDb(t.RmsDb),
RoleText.FmtDb(t.PeakDb), diffText, judgeText, clipText,
t.SilencePercent.ToString("0.0") & "%", RoleText.FmtTime(t.DurationSec), t.Codec)
Next

Dim lines As New List(Of String)
If report.HasMic Then
lines.Add("基準マイク: " & report.MicTrackName & "(平均 " & RoleText.FmtDb(report.MicRmsDb) & ")")
lines.Add("目標差: ゲームはマイクより6〜12dB下、BGMは14〜24dB下")
lines.Add("")
End If
For Each item In report.Items
lines.Add(item.Advice)
Next
lines.Add("")
lines.Add("")
lines.AddRange(report.ClipVerdicts)
lines.Add("")
lines.Add("")
lines.AddRange(report.OverallAdvice)
_reportBox.Text = String.Join(vbCrLf, lines)

Dim clipLines As New List(Of String)
For Each t In _analysis.Tracks
clipLines.Add("■ " & RoleText.RoleName(t.Role) & "(" & t.DisplayName & ")")
If t.ClipSegments.Count = 0 Then
clipLines.Add(" 音割れ区間なし")
Else
Dim shown = 0
For Each seg In t.ClipSegments
clipLines.Add(" " & RoleText.FmtTime(seg.StartSec) & " 〜 " & RoleText.FmtTime(seg.EndSec))
shown += 1
If shown >= 100 Then
clipLines.Add("...(以下省略、全" & t.ClipSegments.Count.ToString() & "区間)")
Exit For
End If
Next
End If
Next
_clipBox.Text = String.Join(vbCrLf, clipLines)
End Sub
End Class
