; Inno Setup script for the Windows installer of Kodu Game Lab Reborn.
; Build it with installer\Build-Installer.ps1, which publishes the game first and passes the defines.

#ifndef AppVersion
  #error AppVersion is not defined. Use installer\Build-Installer.ps1.
#endif
#ifndef SourceDir
  #error SourceDir (the publish folder) is not defined. Use installer\Build-Installer.ps1.
#endif
#ifndef OutputDir
  #define OutputDir "output"
#endif

#define AppName "Kodu Game Lab Reborn"
#define AppExe "Boku.exe"
#define SettingsExe "BokuSettings.exe"
#define LevelProgId "KoduGameLabReborn.Level"

[Setup]
; Identifies the product for upgrades and uninstall: never change it.
AppId={{6F1D3B52-0C7E-4E4B-9A61-2E5C8B7D4A19}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Kodu Game Lab Reborn
AppPublisherURL=https://github.com/czM1K3/KoduGameLabReborn
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE.TXT
; Installs for the current user without admin rights, or for all users if chosen in the first dialog.
; The game writes only to Documents\SavedGames\Boku, so a read-only program folder is fine.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
; The game's single-instance mutex (Program.cs): setup and uninstall ask to close a running game.
AppMutex=Local\Boku
ChangesAssociations=yes
SetupIconFile=..\Boku\Icon.ico
UninstallDisplayIcon={app}\{#AppExe}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
OutputDir={#OutputDir}
OutputBaseFilename=KoduGameLabReborn-{#AppVersion}-win-x64-setup

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "kodu2"; Description: "Open .Kodu2 world files with {#AppName}"; GroupDescription: "File associations:"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: recursesubdirs createallsubdirs ignoreversion
Source: "..\LICENSE.TXT"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
; The settings shortcut's old name, left behind when upgrading an earlier install.
Type: files; Name: "{group}\Kodu Settings.lnk"

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"
Name: "{group}\Configure {#AppName}"; Filename: "{app}\{#SettingsExe}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Tasks: desktopicon

[Registry]
; HKA is HKCU or HKLM, following the install mode.
; Uninstall runs these backwards: the first line removes .Kodu2 itself once nothing else is left in it.
Root: HKA; Subkey: "Software\Classes\.Kodu2"; Flags: uninsdeletekeyifempty; Tasks: kodu2
Root: HKA; Subkey: "Software\Classes\.Kodu2\OpenWithProgids"; ValueType: string; ValueName: "{#LevelProgId}"; ValueData: ""; Flags: uninsdeletevalue uninsdeletekeyifempty; Tasks: kodu2
Root: HKA; Subkey: "Software\Classes\.Kodu2"; ValueType: string; ValueName: ""; ValueData: "{#LevelProgId}"; Flags: uninsdeletevalue uninsdeletekeyifempty; Tasks: kodu2; Check: Kodu2IsFree
Root: HKA; Subkey: "Software\Classes\{#LevelProgId}"; ValueType: string; ValueName: ""; ValueData: "Kodu world"; Flags: uninsdeletekey; Tasks: kodu2
Root: HKA; Subkey: "Software\Classes\{#LevelProgId}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExe},0"; Tasks: kodu2
Root: HKA; Subkey: "Software\Classes\{#LevelProgId}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" /Import ""%1"""; Tasks: kodu2

[Code]
// Don't take .Kodu2 away from another program (the original Kodu): uninstalling would then leave it unassigned.
// This one is listed under "Open with" either way.
function Kodu2IsFree: Boolean;
var
  Current: String;
begin
  Result := not RegQueryStringValue(HKCR, '.Kodu2', '', Current) or (Current = '') or (Current = '{#LevelProgId}');
end;

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent
