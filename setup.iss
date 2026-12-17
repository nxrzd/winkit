[Setup]
AppId=nxrzd.WinKit
AppName=WinKit
AppVersion=0.3.0
AppPublisher=nxrzd
DefaultDirName={autopf}\WinKit
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputDir=out\delivery
OutputBaseFilename=WinKit-Setup
Compression=lzma2/fast
SolidCompression=yes
UninstallDisplayIcon={app}\WinKit.exe
CloseApplications=yes
[Files]
Source: "out\publish\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion
[Icons]
Name: "{commonprograms}\WinKit"; Filename: "{app}\WinKit.exe"
[Run]
Filename: "{app}\WinKit.exe"; Description: "Launch WinKit"; Flags: postinstall nowait skipifsilent
