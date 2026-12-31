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

[Files]
Source: "publish-winget\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"

[Registry]
; Configure autostart for the current user. An update leaves it off if it is off in ClipTyper's settings.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: """{app}\{#MyAppExeName}"""; Check: IsAutoStartWanted
; Removed on uninstall in any case: ClipTyper adds it itself when it is switched on in the settings later
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#MyAppName}"; Flags: dontcreatekey uninsdeletevalue

[Run]
; Interactive install: show checkbox to launch the app
Filename: "{app}\{#MyAppExeName}"; Flags: nowait postinstall; Description: "Launch ClipTyper"; Check: IsNotSilent
; Silent install (e.g. via Winget): launch automatically in the background.
; Pass /NOLAUNCH to skip this (used by the Chocolatey package for unattended installs).
Filename: "{app}\{#MyAppExeName}"; Flags: nowait; Check: IsSilent

[Code]
const
  WM_CLOSE = $0010;

function GetCurrentProcessId: DWORD;
  external 'GetCurrentProcessId@kernel32.dll stdcall';
function ProcessIdToSessionId(ProcessId: DWORD; var SessionId: DWORD): BOOL;
  external 'ProcessIdToSessionId@kernel32.dll stdcall';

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

// False when "Start ClipTyper with Windows" was switched off before this update
function IsAutoStartWanted: Boolean;
var
  Content: AnsiString;
  Settings: String;
begin
  Result := True;
  if LoadStringFromFile(ExpandConstant('{userappdata}\ClipTyper\settings.json'), Content) then
  begin
    Settings := String(Content);
    StringChangeEx(Settings, ' ', '', True);
    Result := Pos('"AutoStartEnabled":false', Settings) = 0;
  end;
end;

procedure EndByForce(Filter: String);
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im ClipTyper.exe' + Filter, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(500);
end;

// Closes a running ClipTyper. From v1.8.2 on it ends by itself when asked: typing stops and no key
// stays pressed. Older versions, or one that does not answer, are ended by force.
procedure CloseClipTyper;
var
  Wnd: HWND;
  Waited: Integer;
  SessionId: DWORD;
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
  // On a server others may be using ClipTyper as well. The mutex only exists in this Windows session.
  if ProcessIdToSessionId(GetCurrentProcessId, SessionId) then
    EndByForce(Format(' /fi "SESSION eq %d"', [SessionId]));
  if CheckForMutexes('{#ClipTyperMutex}') then
    EndByForce('');
end;

function InitializeSetup(): Boolean;
begin
  Result := True;
  // Always close a running ClipTyper without asking, silent (e.g. Winget) or not. The AppMutex prompt
  // that follows only appears if that failed, e.g. because ClipTyper runs as administrator.
  if WizardSilent or CheckForMutexes('{#ClipTyperMutex}') then
    CloseClipTyper;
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
  // ClipTyper may have been started again in the meantime
  if WizardSilent or CheckForMutexes('{#ClipTyperMutex}') then
    CloseClipTyper;
  Result := '';
end;
