#define ClipTyperMutex "Local\ClipTyper_SingleInstance_Mutex,ClipTyper_SingleInstance_Mutex"
#define MyAppName "ClipTyper"
; Default for local builds; CI passes the tag version with /DMyAppVersion=...
#ifndef MyAppVersion
  #define MyAppVersion "1.8.2"
#endif
#define MyAppPublisher "unpaved028"
#define MyAppExeName "ClipTyper.exe"
; File version must be numeric: "1.8.0-beta1" -> "1.8.0"
#define MyAppNumericVersion Copy(MyAppVersion, 1, Pos("-", MyAppVersion + "-") - 1)

[Setup]
; Unique AppId for version upgrades
AppId={{8B8EE0F4-FE28-44A7-8E3B-2A0CE67BCBEF}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
VersionInfoVersion={#MyAppNumericVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={userpf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
; Uninstall icon
UninstallDisplayIcon={app}\{#MyAppExeName}
; Same multi-size icon as the app (installer window, setup EXE in Explorer)
SetupIconFile=media\ClipTyper.ico
OutputDir=.
OutputBaseFilename=ClipTyper-Setup
Compression=lzma
SolidCompression=yes
; Runs entirely in user space (no admin rights required)
PrivilegesRequired=lowest
; ClipTyper.exe is an x64 program: x64 Windows, and Windows 11 on Arm with its x64 emulation
ArchitecturesAllowed=x64compatible
DisableWelcomePage=yes
DisableDirPage=yes
; Mutex check to detect running ClipTyper process & close applications automatically
AppMutex={#ClipTyperMutex}
CloseApplications=force

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[Messages]
; Finish page: mention the update check, the only network call ClipTyper makes
english.FinishedLabel=Setup has finished installing [name] on your computer.%n%nClipTyper checks GitHub for a new version at most once a day. You can turn this off in Settings > General.
german.FinishedLabel=[name] wurde auf Ihrem Computer installiert.%n%nClipTyper prüft höchstens einmal am Tag auf GitHub, ob es eine neue Version gibt. Das lässt sich in den Einstellungen unter „General“ abschalten.

[CustomMessages]
english.CloseRunningApp=ClipTyper is running. Setup will close it to install the update.%n%nClick OK to continue.
german.CloseRunningApp=ClipTyper läuft gerade. Das Setup beendet es, um das Update zu installieren.%n%nZum Fortfahren auf OK klicken.

[Files]
Source: "publish-winget\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"

[Registry]
; Configure autostart for the current user
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue

[Run]
; Interactive install: show checkbox to launch the app
Filename: "{app}\{#MyAppExeName}"; Flags: nowait postinstall; Description: "Launch ClipTyper"; Check: IsNotSilent
; Silent install (e.g. via Winget): launch automatically in the background.
; Pass /NOLAUNCH to skip this (used by the Chocolatey package for unattended installs).
Filename: "{app}\{#MyAppExeName}"; Flags: nowait; Check: IsSilent

[Code]
const
  WM_CLOSE = $0010;

function NoLaunchRequested: Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/NOLAUNCH') = 0 then
      Result := True;
end;

function IsSilent: Boolean;
begin
  Result := WizardSilent and not NoLaunchRequested;
end;

function IsNotSilent: Boolean;
begin
  Result := not WizardSilent;
end;

// Closes a running ClipTyper. From v1.8.2 on it ends by itself when asked: typing stops and no key
// stays pressed. Older versions, or one that does not answer, are ended by force.
procedure CloseClipTyper;
var
  Wnd: HWND;
  Waited, ResultCode: Integer;
begin
  Wnd := FindWindowByWindowName('ClipTyper message window'); // SingleInstance.cs
  if (Wnd <> 0) and PostMessage(Wnd, WM_CLOSE, 0, 0) then
  begin
    Waited := 0;
    while CheckForMutexes('{#ClipTyperMutex}') and (Waited < 3000) do
    begin
      Sleep(100);
      Waited := Waited + 100;
    end;
  end;
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im ClipTyper.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(500);
end;

function InitializeSetup(): Boolean;
begin
  Result := True;
  // Silent (e.g. Winget): nobody can answer the AppMutex prompt that follows, so close ClipTyper before it
  if WizardSilent then
    CloseClipTyper
  // Interactive update: offer to close the running ClipTyper instead of the "close it manually" prompt
  else if CheckForMutexes('{#ClipTyperMutex}') then
  begin
    if MsgBox(CustomMessage('CloseRunningApp'), mbConfirmation, MB_OKCANCEL) = IDOK then
      CloseClipTyper
    else
      Result := False;
  end;
end;

function InitializeUninstall(): Boolean;
begin
  Result := True;
  // Silent uninstall (Winget / Chocolatey) cannot answer the "ClipTyper is running" prompt: close it first
  if UninstallSilent then
    CloseClipTyper;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  // Silent only: ClipTyper may have been started again in the meantime. With somebody at the screen,
  // Setup shows its own page for programs that use the file.
  if WizardSilent then
    CloseClipTyper;
  Result := '';
end;
