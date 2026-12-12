#define AppVersion "3.3.0"
[Setup]
AppId=LarpControl.Windows
AppName=Runtime Control
AppVersion={#AppVersion}
AppVerName=Runtime Control {#AppVersion} Pro
AppPublisher=the-decrypter
AppPublisherURL=https://github.com/the-decrypter/runtime-control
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
Name: "{autoprograms}\Runtime Control"; Filename: "{app}\LARP Control.exe"
Name: "{autodesktop}\Runtime Control"; Filename: "{app}\LARP Control.exe"; Tasks: desktopicon
[Run]
Filename: "{app}\LARP Control.exe"; Description: "Open Runtime Control"; Parameters: "{code:LarpSetupArgument}"; Flags: nowait postinstall skipifsilent; Check: not DownloadLarp
Filename: "{app}\LARP Control.exe"; Parameters: "--install-larp"; Flags: nowait skipifsilent; Check: DownloadLarp


[Code]
var
  LarpSetup: TInputOptionWizardPage;

procedure InitializeWizard;
begin
  LarpSetup := CreateInputOptionPage(wpSelectDir, 'LarpCity setup',
    'Do you already have the LarpCity files?',
    'LarpCity runs the game. The launcher can download the official runtime after setup. Game files are selected separately.',
    True, False);
  LarpSetup.Add('Yes, use my existing LarpCity files');
  LarpSetup.Add('No, download and install LarpCity automatically');
  LarpSetup.Add('Decide later');
  LarpSetup.SelectedValueIndex := 0;
end;

function DownloadLarp: Boolean;
begin
  Result := Assigned(LarpSetup) and (LarpSetup.SelectedValueIndex = 1);
end;

function LarpSetupArgument(Param: String): String;
begin
  Result := '';
  if Assigned(LarpSetup) and (LarpSetup.SelectedValueIndex = 0) then
    Result := '--choose-larp';
end;
