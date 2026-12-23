#define MyAppName "NZip"
#define MyAppVersion "2.8.0"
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
DefaultDirName={localappdata}\Programs\NZip
DefaultGroupName=NZip
UninstallDisplayIcon={app}\NZip.Native.exe
OutputDir={#OutputDir}
OutputBaseFilename=NZip-Lite-Setup-x64
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=lowest
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
SetupLogging=yes
InfoBeforeFile=Lite-Requirements.txt
ChangesAssociations=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"
Name: "archiveassoc"; Description: "Register NZip for ZIP, RAR, 7Z, TAR, CAB, ISO, WIM and compressed archive files"; GroupDescription: "File associations:"; Flags: checkedonce

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\NZip"; Filename: "{app}\NZip.Native.exe"
Name: "{autodesktop}\NZip"; Filename: "{app}\NZip.Native.exe"; Tasks: desktopicon

[Registry]
; Register a native Windows file handler. Windows still asks the user to confirm
; the default app in Settings; this makes NZip available in Open with / Default apps.
Root: HKCU; Subkey: "Software\Classes\NZip.Archive"; ValueType: string; ValueName: ""; ValueData: "NZip Archive"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\NZip.Archive\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\NZip.Archive\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" ""%1"""; Tasks: archiveassoc

Root: HKCU; Subkey: "Software\Classes\.zip\OpenWithProgids"; ValueType: string; ValueName: "NZip.Archive"; ValueData: ""; Flags: uninsdeletevalue; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\.rar\OpenWithProgids"; ValueType: string; ValueName: "NZip.Archive"; ValueData: ""; Flags: uninsdeletevalue; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\.7z\OpenWithProgids"; ValueType: string; ValueName: "NZip.Archive"; ValueData: ""; Flags: uninsdeletevalue; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\.tar\OpenWithProgids"; ValueType: string; ValueName: "NZip.Archive"; ValueData: ""; Flags: uninsdeletevalue; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\.gz\OpenWithProgids"; ValueType: string; ValueName: "NZip.Archive"; ValueData: ""; Flags: uninsdeletevalue; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\.tgz\OpenWithProgids"; ValueType: string; ValueName: "NZip.Archive"; ValueData: ""; Flags: uninsdeletevalue; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\.bz2\OpenWithProgids"; ValueType: string; ValueName: "NZip.Archive"; ValueData: ""; Flags: uninsdeletevalue; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\.xz\OpenWithProgids"; ValueType: string; ValueName: "NZip.Archive"; ValueData: ""; Flags: uninsdeletevalue; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\.cab\OpenWithProgids"; ValueType: string; ValueName: "NZip.Archive"; ValueData: ""; Flags: uninsdeletevalue; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\.iso\OpenWithProgids"; ValueType: string; ValueName: "NZip.Archive"; ValueData: ""; Flags: uninsdeletevalue; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\.wim\OpenWithProgids"; ValueType: string; ValueName: "NZip.Archive"; ValueData: ""; Flags: uninsdeletevalue; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\.tbz2\OpenWithProgids"; ValueType: string; ValueName: "NZip.Archive"; ValueData: ""; Flags: uninsdeletevalue; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\.txz\OpenWithProgids"; ValueType: string; ValueName: "NZip.Archive"; ValueData: ""; Flags: uninsdeletevalue; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\.tzst\OpenWithProgids"; ValueType: string; ValueName: "NZip.Archive"; ValueData: ""; Flags: uninsdeletevalue; Tasks: archiveassoc

Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Native archive manager by N Tech"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".zip"; ValueData: "NZip.Archive"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".rar"; ValueData: "NZip.Archive"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".7z"; ValueData: "NZip.Archive"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tar"; ValueData: "NZip.Archive"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".gz"; ValueData: "NZip.Archive"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tgz"; ValueData: "NZip.Archive"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".bz2"; ValueData: "NZip.Archive"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".xz"; ValueData: "NZip.Archive"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".cab"; ValueData: "NZip.Archive"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".iso"; ValueData: "NZip.Archive"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".wim"; ValueData: "NZip.Archive"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tbz2"; ValueData: "NZip.Archive"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".txz"; ValueData: "NZip.Archive"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\NTech\NZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tzst"; ValueData: "NZip.Archive"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "NZip"; ValueData: "Software\NTech\NZip\Capabilities"; Flags: uninsdeletevalue; Tasks: archiveassoc

; Native Windows Explorer folder context actions. These launch the WinUI app
; directly and keep all file operations local on the machine.
Root: HKCU; Subkey: "Software\Classes\Directory\shell\NZipCompressZip"; ValueType: string; ValueName: ""; ValueData: "Compress to ZIP with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\Directory\shell\NZipCompressZip"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\Directory\shell\NZipCompressZip\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --compress-folder ""%1"" --format zip"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\Directory\shell\NZipLockZip"; ValueType: string; ValueName: ""; ValueData: "Compress and lock to ZIP with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\Directory\shell\NZipLockZip"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\Directory\shell\NZipLockZip\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --compress-folder ""%1"" --format zip --lock"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\Directory\shell\NZipCompress7z"; ValueType: string; ValueName: ""; ValueData: "Compress to 7Z with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\Directory\shell\NZipCompress7z"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\Directory\shell\NZipCompress7z\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --compress-folder ""%1"" --format 7z"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\Directory\shell\NZipLock7z"; ValueType: string; ValueName: ""; ValueData: "Compress and lock to 7Z with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\Directory\shell\NZipLock7z"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\Directory\shell\NZipLock7z\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --compress-folder ""%1"" --format 7z --lock"; Tasks: archiveassoc


; Native Windows Explorer file context actions (same archive choices as folder actions).
Root: HKCU; Subkey: "Software\Classes\*\shell\NZipCompressZip"; ValueType: string; ValueName: ""; ValueData: "Compress to ZIP with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\*\shell\NZipCompressZip"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\*\shell\NZipCompressZip\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --compress-file ""%1"" --format zip"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\*\shell\NZipLockZip"; ValueType: string; ValueName: ""; ValueData: "Compress and lock to ZIP with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\*\shell\NZipLockZip"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\*\shell\NZipLockZip\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --compress-file ""%1"" --format zip --lock"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\*\shell\NZipCompress7z"; ValueType: string; ValueName: ""; ValueData: "Compress to 7Z with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\*\shell\NZipCompress7z"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\*\shell\NZipCompress7z\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --compress-file ""%1"" --format 7z"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\*\shell\NZipLock7z"; ValueType: string; ValueName: ""; ValueData: "Compress and lock to 7Z with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\*\shell\NZipLock7z"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\*\shell\NZipLock7z\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --compress-file ""%1"" --format 7z --lock"; Tasks: archiveassoc


; Archive actions for Windows Explorer, independent of the current default app.
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\NZipOpen"; ValueType: string; ValueName: ""; ValueData: "Open with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\NZipOpen"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\NZipOpen\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --open-archive ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\NZipExtractHere"; ValueType: string; ValueName: ""; ValueData: "Extract Here with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\NZipExtractHere"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\NZipExtractHere\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-here ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\NZipExtractToFolder"; ValueType: string; ValueName: ""; ValueData: "Extract to folder with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\NZipExtractToFolder"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.zip\shell\NZipExtractToFolder\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-to-folder ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\NZipOpen"; ValueType: string; ValueName: ""; ValueData: "Open with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\NZipOpen"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\NZipOpen\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --open-archive ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\NZipExtractHere"; ValueType: string; ValueName: ""; ValueData: "Extract Here with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\NZipExtractHere"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\NZipExtractHere\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-here ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\NZipExtractToFolder"; ValueType: string; ValueName: ""; ValueData: "Extract to folder with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\NZipExtractToFolder"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.rar\shell\NZipExtractToFolder\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-to-folder ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\NZipOpen"; ValueType: string; ValueName: ""; ValueData: "Open with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\NZipOpen"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\NZipOpen\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --open-archive ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\NZipExtractHere"; ValueType: string; ValueName: ""; ValueData: "Extract Here with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\NZipExtractHere"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\NZipExtractHere\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-here ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\NZipExtractToFolder"; ValueType: string; ValueName: ""; ValueData: "Extract to folder with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\NZipExtractToFolder"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.7z\shell\NZipExtractToFolder\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-to-folder ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\NZipOpen"; ValueType: string; ValueName: ""; ValueData: "Open with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\NZipOpen"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\NZipOpen\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --open-archive ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\NZipExtractHere"; ValueType: string; ValueName: ""; ValueData: "Extract Here with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\NZipExtractHere"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\NZipExtractHere\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-here ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\NZipExtractToFolder"; ValueType: string; ValueName: ""; ValueData: "Extract to folder with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\NZipExtractToFolder"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tar\shell\NZipExtractToFolder\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-to-folder ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\NZipOpen"; ValueType: string; ValueName: ""; ValueData: "Open with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\NZipOpen"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\NZipOpen\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --open-archive ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\NZipExtractHere"; ValueType: string; ValueName: ""; ValueData: "Extract Here with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\NZipExtractHere"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\NZipExtractHere\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-here ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\NZipExtractToFolder"; ValueType: string; ValueName: ""; ValueData: "Extract to folder with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\NZipExtractToFolder"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.gz\shell\NZipExtractToFolder\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-to-folder ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\NZipOpen"; ValueType: string; ValueName: ""; ValueData: "Open with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\NZipOpen"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\NZipOpen\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --open-archive ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\NZipExtractHere"; ValueType: string; ValueName: ""; ValueData: "Extract Here with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\NZipExtractHere"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\NZipExtractHere\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-here ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\NZipExtractToFolder"; ValueType: string; ValueName: ""; ValueData: "Extract to folder with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\NZipExtractToFolder"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shell\NZipExtractToFolder\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-to-folder ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\NZipOpen"; ValueType: string; ValueName: ""; ValueData: "Open with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\NZipOpen"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\NZipOpen\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --open-archive ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\NZipExtractHere"; ValueType: string; ValueName: ""; ValueData: "Extract Here with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\NZipExtractHere"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\NZipExtractHere\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-here ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\NZipExtractToFolder"; ValueType: string; ValueName: ""; ValueData: "Extract to folder with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\NZipExtractToFolder"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.bz2\shell\NZipExtractToFolder\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-to-folder ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\NZipOpen"; ValueType: string; ValueName: ""; ValueData: "Open with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\NZipOpen"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\NZipOpen\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --open-archive ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\NZipExtractHere"; ValueType: string; ValueName: ""; ValueData: "Extract Here with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\NZipExtractHere"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\NZipExtractHere\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-here ""%1"""; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\NZipExtractToFolder"; ValueType: string; ValueName: ""; ValueData: "Extract to folder with NZip"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\NZipExtractToFolder"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\NZip.Native.exe,0"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.xz\shell\NZipExtractToFolder\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NZip.Native.exe"" --extract-to-folder ""%1"""; Tasks: archiveassoc



; Native Explorer Preview Handler. It runs in prevhost.exe and loads the
; adjacent Rust engine DLL from the Preview directory. User-level registration
; avoids requiring administrator rights.
Root: HKCU; Subkey: "Software\Classes\CLSID\{{C4F7E22B-6A90-4B2C-8F0C-3E6D9A4B2101}}"; ValueType: string; ValueName: ""; ValueData: "NZip Archive Preview Handler"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\CLSID\{{C4F7E22B-6A90-4B2C-8F0C-3E6D9A4B2101}}"; ValueType: string; ValueName: "AppID"; ValueData: "{{D7E64977-9B38-4F1D-BDF3-2F0E7C9A0D61}}"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\CLSID\{{C4F7E22B-6A90-4B2C-8F0C-3E6D9A4B2101}}\InprocServer32"; ValueType: string; ValueName: ""; ValueData: "{app}\Preview\NZipPreview.dll"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\CLSID\{{C4F7E22B-6A90-4B2C-8F0C-3E6D9A4B2101}}\InprocServer32"; ValueType: string; ValueName: "ThreadingModel"; ValueData: "Apartment"; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\AppID\{{D7E64977-9B38-4F1D-BDF3-2F0E7C9A0D61}}"; ValueType: string; ValueName: "DllSurrogate"; ValueData: "prevhost.exe"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\PreviewHandlers"; ValueType: string; ValueName: "{{C4F7E22B-6A90-4B2C-8F0C-3E6D9A4B2101}}"; ValueData: "NZip Archive Preview"; Flags: uninsdeletevalue; Tasks: archiveassoc

Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.zip\shellex\{{8895B1C6-B41F-4C1C-A562-0D564250836F}}"; ValueType: string; ValueName: ""; ValueData: "{{C4F7E22B-6A90-4B2C-8F0C-3E6D9A4B2101}}"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.7z\shellex\{{8895B1C6-B41F-4C1C-A562-0D564250836F}}"; ValueType: string; ValueName: ""; ValueData: "{{C4F7E22B-6A90-4B2C-8F0C-3E6D9A4B2101}}"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tar\shellex\{{8895B1C6-B41F-4C1C-A562-0D564250836F}}"; ValueType: string; ValueName: ""; ValueData: "{{C4F7E22B-6A90-4B2C-8F0C-3E6D9A4B2101}}"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.cab\shellex\{{8895B1C6-B41F-4C1C-A562-0D564250836F}}"; ValueType: string; ValueName: ""; ValueData: "{{C4F7E22B-6A90-4B2C-8F0C-3E6D9A4B2101}}"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tgz\shellex\{{8895B1C6-B41F-4C1C-A562-0D564250836F}}"; ValueType: string; ValueName: ""; ValueData: "{{C4F7E22B-6A90-4B2C-8F0C-3E6D9A4B2101}}"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.tbz2\shellex\{{8895B1C6-B41F-4C1C-A562-0D564250836F}}"; ValueType: string; ValueName: ""; ValueData: "{{C4F7E22B-6A90-4B2C-8F0C-3E6D9A4B2101}}"; Flags: uninsdeletekey; Tasks: archiveassoc
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.txz\shellex\{{8895B1C6-B41F-4C1C-A562-0D564250836F}}"; ValueType: string; ValueName: ""; ValueData: "{{C4F7E22B-6A90-4B2C-8F0C-3E6D9A4B2101}}"; Flags: uninsdeletekey; Tasks: archiveassoc

[Run]
Filename: "{app}\NZip.Native.exe"; Description: "Launch NZip"; Flags: postinstall nowait skipifsilent
