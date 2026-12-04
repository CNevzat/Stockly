#ifndef PublishDir
#error PublishDir must point to the self-contained win-x64 publish directory.
#endif
#ifndef OutputDir
#define OutputDir "."
#endif
[Setup]
AppId={{D1FBB731-C993-4D63-ACCE-1A04D0E08C21}
AppName=Stockly
AppVersion=0.1.0
DefaultDirName={localappdata}\Programs\Stockly
DefaultGroupName=Stockly
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=Stockly-0.1.0-win-x64-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\Stockly.Desktop.exe
[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{group}\Stockly"; Filename: "{app}\Stockly.Desktop.exe"
[Run]
Filename: "{app}\Stockly.Desktop.exe"; Description: "Stockly uygulamasını aç"; Flags: nowait postinstall skipifsilent
