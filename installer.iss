; Creates app-Setup.exe in the dist folder. Build the program first with build.ps1.
#define App "SimpleMouseControl"
#define Version "1.0.0"

[Setup]
AppId=SimpleMouseControl
AppName={#App}
AppVersion={#Version}
AppPublisher=lealbbruno
AppPublisherURL=https://github.com/lealbbruno/{#App}
VersionInfoVersion={#Version}
DefaultDirName={localappdata}\Programs\{#App}
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputDir=dist
OutputBaseFilename={#App}-Setup
SetupIconFile=src\icon.ico
UninstallDisplayIcon={app}\{#App}.exe
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
CloseApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"

[Files]
Source: "app\{#App}.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "app\*.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "app\WebView2-LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#App}"; Filename: "{app}\{#App}.exe"; Parameters: "--open"
Name: "{autodesktop}\{#App}"; Filename: "{app}\{#App}.exe"; Parameters: "--open"; Tasks: desktopicon

[Run]
Filename: "{app}\{#App}.exe"; Parameters: "--open"; Description: "{cm:LaunchProgram,{#App}}"; Flags: nowait postinstall skipifsilent

[Code]
// the program lives in the tray, so it has to be closed before its files are replaced or removed
procedure CloseApp;
var Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im {#App}.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(500);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseApp;
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    CloseApp;
    // the program adds itself to the Windows startup; settings in %LOCALAPPDATA%\{#App} are kept
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#App}');
  end;
end;
