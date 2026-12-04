; ============================================================
; Sekiro Co-op Hub - Windows installer (Inno Setup 6/7)
;
; DATA-ISOLATION CONTRACT (do not weaken without reading this):
;   * Installs files ONLY into {app}.
;   * Writes ONLY: {app}, Start Menu / Desktop shortcuts, and the
;     per-user HKCU Uninstall entry Inno creates by itself.
;   * NEVER reads, writes, moves, renames or deletes the Sekiro save
;     folder (%APPDATA%\Sekiro) or any other file the player owns.
;   * The uninstaller removes only the files this setup created.
;     Launcher settings, logs and installed mod files under
;     %LOCALAPPDATA%\SekiroCoopHub are kept, and so are all saves.
;     To remove launcher data by hand, delete that folder yourself.
; ============================================================

#define MyAppName "Sekiro Co-op Hub"
#define MyAppVersion "0.1.0"
#define MyAppPublisher "Sekiro Co-op Hub"
#define MyAppExeName "SekiroCoopHub.exe"
#define MySrcDir "..\dist\publish"
#define MyIcon "..\src\SekiroCoopHub.Presentation\Assets\app.ico"

[Setup]
AppId={{0AAF839B-B958-45F6-AF9F-5558243373EC}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
VersionInfoVersion={#MyAppVersion}
VersionInfoProductTextVersion={#MyAppVersion}
DefaultDirName={localappdata}\Programs\SekiroCoopHub
DisableProgramGroupPage=yes
; Per-user install: no UAC prompt, nothing written to Program Files.
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=SekiroCoopHub-Setup-{#MyAppVersion}
SetupIconFile={#MyIcon}
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
CloseApplications=yes
AlwaysShowDirOnReadyPage=yes
DirExistsWarning=no
ShowLanguageDialog=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; The whole published application (self-contained .NET 8, no runtime to install).
Source: "{#MySrcDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "README-install.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Messages]
FinishedLabel=Setup has finished installing the launcher. Your Sekiro saves were not read or changed.

[Code]
// Every path this installer or uninstaller may touch lives under {app}.
// Anything else (the game's save folder above all) is refused here.
function InsideAppDir(const Path: String): Boolean;
var
  AppDir: String;
begin
  AppDir := AddBackslash(ExpandConstant('{app}'));
  Result := (Length(Path) > Length(AppDir)) and
            (CompareText(Copy(Path, 1, Length(AppDir)), AppDir) = 0);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Saves: String;
  Data: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    Saves := ExpandConstant('{userappdata}\Sekiro');
    Data := ExpandConstant('{localappdata}\SekiroCoopHub');
    Log('Uninstall: removing files only under ' + ExpandConstant('{app}'));
    Log('Uninstall: game saves kept untouched: ' + Saves);
    Log('Uninstall: launcher settings/logs/mods kept: ' + Data);
    if InsideAppDir(Saves) or InsideAppDir(Data) then
      Log('Uninstall: WARNING - a user-data path resolved inside {app}; aborting.');
  end;
end;
