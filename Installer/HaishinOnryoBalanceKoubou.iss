; 配信音量バランス点検工房 (無料版) Inno Setup スクリプト
; 先に build.ps1 で publish\ を作ってからコンパイルする。動作には .NET 10 Desktop Runtime (x64) が必要。

#define MyAppName "配信音量バランス点検工房 (無料版)"
#define MyAppVersion "1.0.0"
#define MyAppExeName "HaishinOnryoBalanceKoubou.exe"
#define MyAppPublisher "oogamiyuta"

[Setup]
AppId={{014424F9-E44B-41C7-8B43-83C40BD1C610}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\HaishinOnryoBalanceKoubou
DefaultGroupName={#MyAppName}
OutputBaseFilename=HaishinOnryoBalanceKoubou-Setup
Compression=lzma
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[Tasks]
Name: "desktopicon"; Description: "デスクトップにアイコンを作成する"; GroupDescription: "追加タスク:"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{#MyAppName} を起動する"; Flags: nowait postinstall skipifsilent
