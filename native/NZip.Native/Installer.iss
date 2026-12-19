#define MyAppName "NZip"
#define MyAppVersion "2.0.0"
#ifndef SourceDir
  #define SourceDir "publish"
#endif
#ifndef OutputDir
  #define OutputDir "output"
#endif
[Setup]
AppId={{C38BC885-8A4C-4A68-A9D5-1A98F80E2913}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=N Tech
DefaultDirName={autopf}\NZip
DefaultGroupName=NZip
UninstallDisplayIcon={app}\NZip.Native.exe
OutputDir={#OutputDir}
OutputBaseFilename=NZip-Setup-x64
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"
[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{group}\NZip"; Filename: "{app}\NZip.Native.exe"
Name: "{autodesktop}\NZip"; Filename: "{app}\NZip.Native.exe"; Tasks: desktopicon
[Run]
Filename: "{app}\NZip.Native.exe"; Description: "Launch NZip"; Flags: postinstall nowait skipifsilent
