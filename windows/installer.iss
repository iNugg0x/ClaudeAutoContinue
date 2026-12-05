#define AppName "Claude Auto Continue"
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define AppPublisher "iNugg0x"
#define AppExeName "ClaudeAutoContinue.exe"

[Setup]
AppId={{A7C5D80B-78A1-4A3B-9E75-6D63E9C2B8F1}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={localappdata}\Programs\Claude Auto Continue
DefaultGroupName=Claude Auto Continue
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\artifacts
OutputBaseFilename=ClaudeAutoContinue-{#AppVersion}-Setup
SetupIconFile=claude-ac.ico
UninstallDisplayIcon={app}\{#AppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64
ArchitecturesAllowed=x64
CloseApplications=force
RestartApplications=no
Uninstallable=yes
VersionInfoVersion={#AppVersion}.0
VersionInfoCompany={#AppPublisher}
VersionInfoDescription=Claude Auto Continue installer
VersionInfoProductName=Claude Auto Continue

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "portuguese"; MessagesFile: "compiler:Languages\Portuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "claude-ac.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Claude Auto Continue"; Filename: "{app}\ClaudeAutoContinue.exe"
Name: "{group}\Uninstall Claude Auto Continue"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Claude Auto Continue"; Filename: "{app}\ClaudeAutoContinue.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\ClaudeAutoContinue.exe"; Description: "Launch Claude Auto Continue"; Flags: postinstall nowait skipifsilent

[UninstallDelete]
; Keep user settings, queue, history and attachments in %LOCALAPPDATA%\ClaudeAutoContinue.
