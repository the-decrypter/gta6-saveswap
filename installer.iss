#define AppVersion "3.1.0"
[Setup]
AppId=LarpControl.Windows
AppName=LARP Control
AppVersion={#AppVersion}
AppVerName=LARP Control {#AppVersion} Pro
AppPublisher=the-decrypter
AppPublisherURL=https://github.com/the-decrypter/larp-control
DefaultDirName={localappdata}\Programs\LARP Control
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
DisableWelcomePage=no
DisableDirPage=no
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
OutputBaseFilename=LARP-Control-Setup-x64
SetupIconFile={#BuildRoot}\LARP-Control.ico
UninstallDisplayIcon={app}\LARP Control.exe
CloseApplications=yes
[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked
[Files]
Source: "{#BuildRoot}\LARP Control\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion
[Icons]
Name: "{autoprograms}\LARP Control"; Filename: "{app}\LARP Control.exe"
Name: "{autodesktop}\LARP Control"; Filename: "{app}\LARP Control.exe"; Tasks: desktopicon
[Run]
Filename: "{app}\LARP Control.exe"; Description: "Open LARP Control"; Flags: nowait postinstall skipifsilent
