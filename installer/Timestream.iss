; Timestream - Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. See LICENSE.txt.
; Timestream installer (Inno Setup 6). Built by release.py:
;   ISCC /DAppVer=1.2.3 /DSrc=<app folder> /DOut=<output folder> /DRepo=<owner/repo> Timestream.iss
; Per-user install, no admin rights needed. Updating keeps the user's settings and data.

#ifndef AppVer
  #define AppVer "0.0.0"
#endif
#ifndef Repo
  #define Repo ""
#endif

[Setup]
AppId={{B6A3E3B2-6E0C-4F0B-9B54-7C1D7F2A9E41}
AppName=Timestream
AppVersion={#AppVer}
AppVerName=Timestream {#AppVer}
AppPublisher=Timestream
#if Repo != ""
AppPublisherURL=https://github.com/{#Repo}
AppSupportURL=https://github.com/{#Repo}/issues
AppUpdatesURL=https://github.com/{#Repo}/releases/latest
#endif
DefaultDirName={localappdata}\Programs\Timestream
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
OutputDir={#Out}
OutputBaseFilename=Timestream-Setup
SetupIconFile={#Src}\src\app.ico
UninstallDisplayIcon={app}\Timestream.exe
UninstallDisplayName=Timestream
WizardStyle=modern
LicenseFile={#Src}\LICENSE.txt
Compression=lzma2/max
SolidCompression=yes
CloseApplications=no
RestartApplications=no
UsePreviousTasks=yes
VersionInfoVersion={#AppVer}
VersionInfoProductName=Timestream
VersionInfoProductVersion={#AppVer}
VersionInfoDescription=Timestream Setup
VersionInfoCompany=Timestream
VersionInfoCopyright=(c) 2026 imadothisforeverfr-sketch. All rights reserved.

[Messages]
WelcomeLabel2=This installs Timestream {#AppVer}: Marvel Rivals hero guides, counter picks and ranked tips.%n%nIf Timestream is already installed, it is updated and keeps your player, settings and data.

[Tasks]
Name: "desktopicon"; Description: "Put a Timestream shortcut on my Desktop"
Name: "startmenu"; Description: "Add Timestream to the Start menu"

[Files]
; program files: always replaced
Source: "{#Src}\*"; DestDir: "{app}"; Excludes: "\config.json,\data,__pycache__,*.log,\state.json"; Flags: ignoreversion recursesubdirs createallsubdirs
; the user's settings and data: only on a fresh install, never overwritten by an update
Source: "{#Src}\config.json"; DestDir: "{app}"; Flags: onlyifdoesntexist
Source: "{#Src}\data\*"; DestDir: "{app}\data"; Flags: onlyifdoesntexist recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Timestream"; Filename: "{app}\Timestream.exe"; WorkingDir: "{app}"; Comment: "Marvel Rivals hero guides, counters and ranked tips"; Tasks: startmenu
Name: "{userdesktop}\Timestream"; Filename: "{app}\Timestream.exe"; WorkingDir: "{app}"; Comment: "Marvel Rivals hero guides, counters and ranked tips"; Tasks: desktopicon

[Registry]
; an older zip version registered itself under this name; Setup's own uninstall entry replaces it
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\Timestream"; ValueType: none; Flags: deletekey dontcreatekey

[Run]
Filename: "{app}\Timestream.exe"; Description: "Open Timestream now"; Flags: nowait postinstall skipifsilent
; one-click update from inside the app (/UPDATE=1): open it again when done
Filename: "{app}\Timestream.exe"; Parameters: "{param:OPENARGS|}"; Flags: nowait; Check: IsAppUpdate

[UninstallDelete]
; settings, downloaded hero data and art live in the app folder
Type: filesandordirs; Name: "{app}"
; made by Settings > Start with Windows
Type: files; Name: "{userstartup}\Timestream.lnk"

[Code]
const
  EVENT_MODIFY_STATE = $0002;

function OpenEvent(dwDesiredAccess: DWORD; bInheritHandle: BOOL; lpName: String): THandle;
  external 'OpenEventW@kernel32.dll stdcall';
function SetEvent(hEvent: THandle): BOOL;
  external 'SetEvent@kernel32.dll stdcall';
function CloseHandle(hObject: THandle): BOOL;
  external 'CloseHandle@kernel32.dll stdcall';

{ Ask a running Timestream to close itself (it listens for this event), then wait for it. }
function CloseTimestream(): Boolean;
var
  h: THandle;
  i: Integer;
begin
  Result := True;
  if not CheckForMutexes('TimestreamAppMutex') then exit;
  for i := 0 to 39 do
  begin
    if (i mod 8) = 0 then
    begin
      h := OpenEvent(EVENT_MODIFY_STATE, False, 'Timestream.Quit');
      if h <> 0 then
      begin
        SetEvent(h);
        CloseHandle(h);
      end;
    end;
    Sleep(250);
    if not CheckForMutexes('TimestreamAppMutex') then exit;
  end;
  Result := not CheckForMutexes('TimestreamAppMutex');
end;

function IsAppUpdate(): Boolean;
begin
  Result := ExpandConstant('{param:UPDATE|0}') = '1';
end;

var
  Finished: Boolean;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssDone then Finished := True;
end;

{ An update started inside the app closed it first. If Setup can't finish, open the version that is still there. }
procedure DeinitializeSetup();
var
  exe: String;
  code: Integer;
begin
  if Finished or not IsAppUpdate() then exit;
  exe := AddBackslash(ExpandConstant('{param:DIR|{localappdata}\Programs\Timestream}')) + 'Timestream.exe';
  if FileExists(exe) then Exec(exe, ExpandConstant('{param:OPENARGS|}'), '', SW_SHOWNORMAL, ewNoWait, code);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not CloseTimestream() then
    Result := 'Timestream is still open. Close it (right-click its icon by the clock > Quit), then click Back and Next.';
end;

function InitializeUninstall(): Boolean;
begin
  Result := True;
  while not CloseTimestream() do
    if MsgBox('Timestream is still open. Close it (right-click its icon by the clock > Quit), then click OK.', mbInformation, MB_OKCANCEL) = IDCANCEL then
    begin
      Result := False;
      exit;
    end;
end;
