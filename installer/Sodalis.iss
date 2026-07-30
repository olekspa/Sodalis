#define AppName "Sodalis"
#ifndef AppVersion
  #define AppVersion "0.1.0-beta.3"
#endif
#ifndef SourceRoot
  #define SourceRoot ".."
#endif

[Setup]
AppId={{DA277756-50C6-438A-AE50-C531E3DD65E8}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=olekspa
AppPublisherURL=https://github.com/olekspa/Sodalis
DefaultDirName={localappdata}\Programs\Sodalis\{#AppVersion}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=output
OutputBaseFilename=Sodalis-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
UninstallDisplayIcon={app}\Sodalis.exe
LicenseFile={#SourceRoot}\LICENSE
WizardStyle=modern

[Tasks]
Name: "codexplugin"; Description: "Add the olekspa Sodalis marketplace and open its Codex install page"; Flags: unchecked

[Dirs]
Name: "{localappdata}\Programs\Sodalis\current"

[Files]
Source: "{#SourceRoot}\artifacts\sodalis\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#SourceRoot}\artifacts\sodalis\*"; DestDir: "{localappdata}\Programs\Sodalis\current"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#SourceRoot}\outer-wilds-telemetry\artifacts\package\*"; DestDir: "{userappdata}\OuterWildsModManager\OWML\Mods\Sodalis.OuterWildsTelemetry"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#SourceRoot}\outer-wilds-telemetry\default-config.json"; DestDir: "{userappdata}\OuterWildsModManager\OWML\Mods\Sodalis.OuterWildsTelemetry"; DestName: "config.json"; Flags: onlyifdoesntexist
Source: "{#SourceRoot}\LICENSE"; DestDir: "{app}"
Source: "{#SourceRoot}\INSTALL_WITH_CHATGPT.md"; DestDir: "{app}"
Source: "{#SourceRoot}\PRIVACY.md"; DestDir: "{app}"
Source: "{#SourceRoot}\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"

[Icons]
Name: "{userdesktop}\Sodalis"; Filename: "{localappdata}\Programs\Sodalis\current\Sodalis.exe"; Parameters: "tray"

[Run]
Filename: "{localappdata}\Programs\Sodalis\current\Sodalis.exe"; Parameters: "setup"; Description: "Configure and validate Sodalis"; Flags: postinstall nowait skipifsilent
Filename: "codex"; Parameters: "plugin marketplace add olekspa/Sodalis"; Tasks: codexplugin; Flags: runhidden waituntilterminated
Filename: "codex://plugins/marketplaces/sodalis/plugins/sodalis"; Tasks: codexplugin; Flags: shellexec nowait

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\Programs\Sodalis\{#AppVersion}"
Type: filesandordirs; Name: "{localappdata}\Programs\Sodalis\current"

[Code]
function InitializeUninstall(): Boolean;
begin
  Result := True;
  MsgBox(
    'Sodalis expedition data under %LOCALAPPDATA%\Sodalis will be preserved. ' +
    'Outer Wilds saves are never removed. Restart Codex Desktop after plugin changes.',
    mbInformation, MB_OK);
end;
