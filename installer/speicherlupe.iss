; Installiert nur für das eigene Konto, deshalb ohne Administratorrechte.
#ifndef AppVersion
  #error AppVersion fehlt
#endif

[Setup]
AppId={{6E0C6B0F-5D2B-4C0B-9A57-2B8A1B7E4D11}
AppName=Speicherlupe
AppVersion={#AppVersion}
AppPublisher=Speicherlupe
AppPublisherURL=https://github.com/FinnH2008/speicherlupe
VersionInfoVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\Speicherlupe
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\release
OutputBaseFilename=Speicherlupe-Setup-{#AppVersion}
SetupIconFile=..\src\Speicherlupe.App\Assets\app.ico
UninstallDisplayIcon={app}\Speicherlupe.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[InstallDelete]
; Alte Programmteile sollen nach einem Update nicht liegen bleiben.
Type: files; Name: "{app}\*.dll"

[Files]
Source: "..\release\app\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{userprograms}\Speicherlupe"; Filename: "{app}\Speicherlupe.exe"
Name: "{userdesktop}\Speicherlupe"; Filename: "{app}\Speicherlupe.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Speicherlupe.exe"; Description: "{cm:LaunchProgram,Speicherlupe}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Speicherlupe.exe"; Flags: nowait; Check: StartAgain

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\Speicherlupe"

[Code]
function StartAgain: Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:NEUSTART|0}') = '1');
end;
