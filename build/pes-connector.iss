; PES Connector installer definition for Inno Setup 6.
; It installs the self-contained staging folder only.
; It does not install drivers, change firewall rules, need internet,
; or include any game file. Review before you run the compiler.
;
; Build order:
;   1. powershell -File build/publish.ps1
;   2. ISCC.exe build\pes-connector.iss
; The output goes to build\output. Sign it only with a certificate you own.

#define AppName "PES Connector"
#define AppVersion "0.2.0"
#define AppPublisher "PES Connector contributors"
#define AppExe "PesConnector.exe"

[Setup]
AppId={{8C3F0B1E-6B7A-4C55-9E2D-1A6C2F5B7D31}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\PES Connector
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=output
OutputBaseFilename=PesConnector-{#AppVersion}-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName={#AppName}
LicenseFile=..\LICENSE
InfoBeforeFile=..\docs\INSTALL-NOTES.txt
DisableWelcomePage=no
SetupLogging=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked

[Files]
Source: "..\artifacts\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "Start {#AppName}"; Flags: nowait postinstall skipifsilent

; Only the companion's own settings and diagnostics folder is removed.
; Game files, Sunshine, Moonlight and any driver stay untouched.
[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\PESConnector"
