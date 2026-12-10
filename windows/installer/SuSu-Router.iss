#define MyAppName "SuSu Router for Windows"
#define MyAppVersion "0.1.0-preview"
#define MyAppPublisher "SuSu Router for Windows"
#define MyAppExeName "SuSu-Router.exe"

[Setup]
AppId={{D7A5F8C0-61D4-4D9A-9C63-82C2D3C4B7E1}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\SuSu Router for Windows
DefaultGroupName={#MyAppName}
OutputDir=..\..\artifacts
OutputBaseFilename=SuSu-Router-Setup
ArchitecturesInstallIn64BitMode=x64
ArchitecturesAllowed=x64
PrivilegesRequired=admin
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}
SetupLogging=yes

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
Source: "..\WebView2RuntimeInstallerX64.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall

[Icons]
Name: "{autoprograms}\SuSu Router for Windows"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\SuSu Router for Windows"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加选项："

[Run]
Filename: "{tmp}\WebView2RuntimeInstallerX64.exe"; Parameters: "/silent /install"; StatusMsg: "正在安装 Microsoft Edge WebView2 Runtime…"; Flags: waituntilterminated runhidden
Filename: "{app}\{#MyAppExeName}"; Description: "启动 SuSu Router for Windows"; Flags: postinstall nowait skipifsilent
