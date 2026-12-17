; Creates app-Setup.exe in the dist folder. Build the program first with build.ps1.
#define App "SimpleMouseControl"
#define Version "1.0.5"
; ISCC /DPreview creates a version that only shows the screens: it installs, closes and changes nothing

[Setup]
AppName={#App}
#ifdef Preview
AppId={#App}Preview
Uninstallable=no
CreateAppDir=no
OutputBaseFilename={#App}-Preview
#else
AppId={#App}
OutputBaseFilename={#App}-Setup
#endif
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
SetupIconFile=src\icon.ico
UninstallDisplayIcon={app}\{#App}.exe
WizardStyle=modern dynamic windows11
WizardImageFile=installer\side.png
WizardImageFileDynamicDark=installer\side.png
WizardSmallImageFile=installer\small.png
WizardSmallImageFileDynamicDark=installer\small.png
ShowLanguageDialog=no
DisableWelcomePage=no
DisableReadyPage=yes
Compression=lzma2/max
SolidCompression=yes
CloseApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Messages]
en.ClickNext=
pt.ClickNext=
en.ClickFinish=
pt.ClickFinish=
en.WelcomeLabel1=Install {#App}
pt.WelcomeLabel1=Instalar o {#App}
en.WelcomeLabel2=Settings for Logitech MX Master mice, without Logi Options+.%n%nInstalls for your user only, with no administrator rights.
pt.WelcomeLabel2=Ajustes dos mouses Logitech MX Master, sem o Logi Options+.%n%nInstala só para o seu usuário, sem pedir administrador.
en.FinishedHeadingLabel=All set
pt.FinishedHeadingLabel=Tudo pronto
en.FinishedLabel={#App} is installed. Its icon is in the tray, next to the clock.
en.FinishedLabelNoIcons={#App} is installed. Its icon is in the tray, next to the clock.
pt.FinishedLabel=O {#App} está instalado. O ícone dele fica na bandeja, perto do relógio.
pt.FinishedLabelNoIcons=O {#App} está instalado. O ícone dele fica na bandeja, perto do relógio.

[CustomMessages]
en.NeedsWebView2={#App} needs the Microsoft WebView2 Runtime, which is missing on this computer.%n%nOpen the Microsoft download page? Then run this installer again.
pt.NeedsWebView2=O {#App} precisa do Microsoft WebView2 Runtime, que não está neste computador.%n%nAbrir a página de download da Microsoft? Depois, abra este instalador de novo.

#ifndef Preview
[Files]
Source: "app\{#App}.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "app\*.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "app\WebView2-LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#App}"; Filename: "{app}\{#App}.exe"; Parameters: "--open"
Name: "{autodesktop}\{#App}"; Filename: "{app}\{#App}.exe"; Parameters: "--open"; Check: WantsDesktopIcon
#endif

[Run]
#ifdef Preview
Filename: "{cmd}"; Parameters: "/c exit"; Description: "{cm:LaunchProgram,{#App}}"; Flags: nowait postinstall skipifsilent runhidden
#else
Filename: "{app}\{#App}.exe"; Parameters: "--open"; Description: "{cm:LaunchProgram,{#App}}"; Flags: nowait postinstall skipifsilent
; an update runs silently and opens the program again: with the window showing after the Update button (/abrir=--open),
; only in the tray after an automatic update (/abrir=--bandeja)
Filename: "{app}\{#App}.exe"; Parameters: "{param:abrir|--open}"; Flags: nowait; Check: WizardSilent
#endif

[Code]
var
  DesktopIcon: TNewCheckBox;

// the interface needs the WebView2 Runtime, which comes with Windows 11 but can be removed
function HasWebView2: Boolean;
var Key, Version: String;
begin
  Key := 'Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  Result := (RegQueryStringValue(HKEY_LOCAL_MACHINE, 'SOFTWARE\WOW6432Node\' + Key, 'pv', Version) or
    RegQueryStringValue(HKEY_CURRENT_USER, 'Software\' + Key, 'pv', Version)) and (Version <> '') and (Version <> '0.0.0.0');
end;

function InitializeSetup: Boolean;
var Code: Integer;
begin
  Result := HasWebView2;
  if not Result then
    if SuppressibleMsgBox(CustomMessage('NeedsWebView2'), mbConfirmation, MB_YESNO, IDNO) = IDYES then
      ShellExec('open', 'https://developer.microsoft.com/microsoft-edge/webview2/', '', '', SW_SHOW, ewNoWait, Code);
end;

function WantsDesktopIcon: Boolean;
begin
  Result := DesktopIcon.Checked;
end;

// the desktop shortcut option sits on the first page, so installing takes a single click
procedure InitializeWizard;
begin
  DesktopIcon := TNewCheckBox.Create(WizardForm);
  DesktopIcon.Parent := WizardForm.WelcomePage;
  DesktopIcon.Left := WizardForm.WelcomeLabel2.Left;
  DesktopIcon.Width := WizardForm.WelcomeLabel2.Width;
  DesktopIcon.Height := ScaleY(22);
  DesktopIcon.Top := WizardForm.WelcomePage.ClientHeight - ScaleY(44);
  DesktopIcon.Anchors := [akLeft, akRight, akBottom];
  DesktopIcon.Caption := CustomMessage('CreateDesktopIcon');
  // when updating, doesn't bring back a shortcut the person has deleted
  DesktopIcon.Checked := FileExists(ExpandConstant('{autodesktop}\{#App}.lnk')) or
    not RegKeyExists(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#App}_is1');
  WizardForm.WelcomeLabel2.Height := DesktopIcon.Top - WizardForm.WelcomeLabel2.Top - ScaleY(8);
#ifdef Preview
  WizardForm.Caption := WizardForm.Caption + ' (preview)';
#endif
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpWelcome then
  begin
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
    WizardForm.ActiveControl := WizardForm.NextButton;
  end;
  if CurPageID = wpFinished then
    WizardForm.ActiveControl := WizardForm.NextButton;
end;

#ifdef Preview
// nothing to copy, so the progress bar is only for show
procedure CurStepChanged(CurStep: TSetupStep);
var I, Code: Integer;
begin
  if CurStep = ssInstall then
  begin
    WizardForm.ProgressGauge.Max := 100;
    for I := 1 to 50 do
    begin
      WizardForm.ProgressGauge.Position := I * 2;
      // waiting for a process lets the window repaint, which Sleep does not
      Exec(ExpandConstant('{cmd}'), '/c exit', '', SW_HIDE, ewWaitUntilTerminated, Code);
    end;
  end;
end;
#else
// the program lives in the tray, so it has to be closed before its files are replaced or removed
function OpenEvent(Access: Cardinal; Inherit: Boolean; Name: String): THandle; external 'OpenEventW@kernel32.dll stdcall';
function SetEvent(Event: THandle): Boolean; external 'SetEvent@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): Boolean; external 'CloseHandle@kernel32.dll stdcall';

procedure CloseApp;
var Code: Integer; Event: THandle;
begin
  // running as administrator (used with Mouse without Borders), only the program itself can close
  Event := OpenEvent(2, False, '{#App}Sair');
  if Event <> 0 then
  begin
    SetEvent(Event);
    CloseHandle(Event);
    Sleep(3000);
  end;
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im {#App}.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(500);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseApp;
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var Code: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    CloseApp;
    // the program adds itself to the Windows startup; settings in %LOCALAPPDATA%\{#App} are kept
    // the task that opens it as administrator; removing it needs permission
    if Exec(ExpandConstant('{sys}\schtasks.exe'), ExpandConstant('/query /tn "{#App} ({username})"'), '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0) then
      ShellExec('runas', ExpandConstant('{sys}\schtasks.exe'), ExpandConstant('/delete /f /tn "{#App} ({username})"'), '', SW_HIDE, ewWaitUntilTerminated, Code);
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#App}');
    // tells the program, if installed again, to add itself to the startup once more
    if DirExists(ExpandConstant('{localappdata}\{#App}')) then
      SaveStringToFile(ExpandConstant('{localappdata}\{#App}\uninstalled'), '', False);
  end;
end;
#endif
