; Inno Setup script. Run installer\build.ps1, which publishes the app first.
#define AppName "ClaudeUpdateWidget"
#define AppVersion "1.0.0"
#define AppExe "ClaudeUpdateWidget.exe"

[Setup]
AppId={{7B0E4C52-9A3D-4F1B-8C66-2D5A1E9F4B17}
AppName={#AppName}
AppVersion={#AppVersion}
; Per-user install: no admin prompt.
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
SetupIconFile=..\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
; Matches the app's single-instance mutex, so setup asks to close a running widget.
AppMutex=ClaudeUpdateWidget.SingleInstance
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
OutputDir=..\dist
OutputBaseFilename={#AppName}-Setup-{#AppVersion}

[Tasks]
Name: "startup"; Description: "Start with Windows"

[Files]
Source: "..\dist\publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"

[Registry]
; Same value the widget's "Start with Windows" menu item reads and writes.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; ValueData: """{app}\{#AppExe}"""; Tasks: startup
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#AppName}"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExe}"; Description: "Start {#AppName}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Settings and partial downloads.
Type: filesandordirs; Name: "{localappdata}\{#AppName}"
