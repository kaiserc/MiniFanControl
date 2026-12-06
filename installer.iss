; Inno Setup 6 Script for MiniFanControl
; Native EC Fan Control & Thermal Monitor for AMD Ryzen Mini PCs

#define MyAppName "MiniFanControl"
#define MyAppVersion "1.6.0"
#define MyAppPublisher "Christian Kaiser"
#define MyAppExeName "MiniFanControl.exe"
#define MyAppHelperExe "minifan-helper.exe"

[Setup]
AppId={{9F82A4B3-5D7E-4F2A-A7E1-8B93C42F15D0}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} v{#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL=https://github.com/kaiserc/MiniFanControl
AppSupportURL=https://github.com/kaiserc/MiniFanControl/issues
AppUpdatesURL=https://github.com/kaiserc/MiniFanControl/releases
VersionInfoVersion={#MyAppVersion}.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion={#MyAppVersion}
VersionInfoDescription={#MyAppName} Setup
VersionInfoCopyright=Copyright (c) Christian Kaiser
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
LicenseFile=LICENSE
OutputDir=dist
OutputBaseFilename=MiniFanControl-Setup-v{#MyAppVersion}
SetupIconFile=app.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
CloseApplications=yes
CloseApplicationsFilter=*.exe
UninstallDisplayIcon={app}\{#MyAppExeName}
#ifdef SIGN_TOOL
SignTool={#SIGN_TOOL}
SignedUninstaller=yes
#ifdef SIGNED_UNINSTALLER_DIR
SignedUninstallerDir={#SIGNED_UNINSTALLER_DIR}
#endif
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "startupicon"; Description: "Start MiniFanControl GUI automatically on Windows login"; GroupDescription: "Windows Integration:"
Name: "servicemode"; Description: "Install Background Service Mode (Zero-UI fan control at boot before login)"; GroupDescription: "Windows Integration:"; Flags: unchecked

[Files]
Source: "{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyAppHelperExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "PawnIOLib.dll"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "PawnIO\*"; DestDir: "{app}\PawnIO"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist
Source: "lang\*"; DestDir: "{app}\lang"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist
Source: "profiles\*"; DestDir: "{app}\profiles"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist
Source: "app.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "app.manifest"; DestDir: "{app}"; Flags: ignoreversion
Source: "logo.png"; DestDir: "{app}"; Flags: ignoreversion
Source: "README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "GUIDE.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "VERSION"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app.ico"
Name: "{group}\Hardware Diagnostic Helper"; Filename: "{app}\{#MyAppHelperExe}"; Parameters: "status"
Name: "{group}\User & Tuning Guide"; Filename: "{app}\GUIDE.md"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app.ico"; Tasks: desktopicon

[Run]
Filename: "{sys}\schtasks.exe"; Parameters: "/Create /F /RL HIGHEST /SC ONLOGON /TN ""MiniFanControl_Autostart"" /TR """"{app}\{#MyAppExeName}"""" --minimized"""; Flags: runhidden; Tasks: startupicon
Filename: "{app}\{#MyAppHelperExe}"; Parameters: "service-install"; Flags: runhidden; Tasks: servicemode
Filename: "{app}\{#MyAppHelperExe}"; Parameters: "service-start"; Flags: runhidden; Tasks: servicemode
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent runascurrentuser

[UninstallRun]
Filename: "{app}\{#MyAppHelperExe}"; Parameters: "service-uninstall"; Flags: runhidden
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /F /TN ""MiniFanControl_Autostart"""; Flags: runhidden
