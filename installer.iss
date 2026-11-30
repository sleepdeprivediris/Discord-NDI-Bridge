; Inno Setup script for Discord NDI Bridge.
; Build with build-installer.ps1 (it publishes the app first, then compiles this).
; Installs per user (no admin prompt), adds Start menu / optional desktop shortcuts,
; and warns if NDI or the Visual C++ runtime is missing.

#define AppName "Discord NDI Bridge"
#define AppVersion "1.0.0"
#define AppPublisher "sleepdeprivediris"
#define AppURL "https://github.com/sleepdeprivediris/Discord-NDI-Bridge"
#define AppExe "DiscordNdiBridge.exe"

[Setup]
AppId={{6F3D2B8A-4C1E-4B7A-9E2D-5A8C1F0B3D47}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}/issues
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=installer
OutputBaseFilename=DiscordNdiBridge-Setup-{#AppVersion}
SetupIconFile=app.ico
UninstallDisplayIcon={app}\{#AppExe}
LicenseFile=LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb,Processing.NDI.Lib.x64.dll"

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\Uninstall {#AppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
function NdiInstalled: Boolean;
var
  Dir: String;
begin
  Result := False;
  Dir := GetEnv('NDI_RUNTIME_DIR_V6');
  if (Dir <> '') and FileExists(AddBackslash(Dir) + 'Processing.NDI.Lib.x64.dll') then Result := True;
  Dir := GetEnv('NDI_RUNTIME_DIR_V5');
  if (Dir <> '') and FileExists(AddBackslash(Dir) + 'Processing.NDI.Lib.x64.dll') then Result := True;
  Dir := GetEnv('NDILIB_REDIST_FOLDER');
  if (Dir <> '') and FileExists(AddBackslash(Dir) + 'Processing.NDI.Lib.x64.dll') then Result := True;
end;

function VcRuntimeInstalled: Boolean;
var
  Installed: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM64, 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64', 'Installed', Installed)
            and (Installed = 1);
end;

procedure OpenUrl(Url: String);
var
  Code: Integer;
begin
  ShellExec('open', Url, '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep <> ssPostInstall then Exit;

  if not VcRuntimeInstalled then
    if MsgBox('The Microsoft Visual C++ Redistributable (x64) is missing. Discord voice will not work without it.' + #13#10#13#10 +
              'Open the download page now?', mbConfirmation, MB_YESNO) = IDYES then
      OpenUrl('https://aka.ms/vs/17/release/vc_redist.x64.exe');

  if not NdiInstalled then
    if MsgBox('NDI does not seem to be installed. Install "NDI Tools" (free) so OBS can receive the audio sources.' + #13#10#13#10 +
              'Open the NDI download page now?', mbConfirmation, MB_YESNO) = IDYES then
      OpenUrl('https://ndi.video/tools/');
end;
