# NZip Native

NZip is being rebuilt as a native archive manager for Windows and Android.

The shipping application is a .NET MAUI 11 application using native WinUI 3 controls on Windows and native Android controls on Android. It does not use a browser, Chromium, Electron, WebView, or an AI service.

## Archive capabilities

- Open RAR, RAR5, 7Z, ZIP, TAR and common compressed TAR/GZIP archives through SharpCompress.
- Browse archive entries, sizes, timestamps and encryption state.
- Extract all or selected entries to a user-selected folder.
- Test archive contents by decompressing entries and checking available checksums.
- Create standard ZIP archives.
- Create 7Z archives using LZMA2 compression.
- Preview small text files.
- Open archives passed from Windows Explorer or Android file managers.
- Register NZip in Windows Open with / Default Apps for ZIP, RAR, 7Z, TAR, GZIP, BZIP2 and XZ associations.
- Offer Android open-with handling for common archive MIME types.
- Keep archive processing on the local device. NZip does not upload files.

RAR is a proprietary, closed compression format. NZip reads and extracts RAR archives but does not create RAR files. It creates ZIP and 7Z archives instead.

## File associations

The Windows installer registers NZip as an available handler for common archive extensions. Windows 10/11 protects the user's default-app choice, so setup does not silently replace another app. After installation, open **Settings → Apps → Default apps**, choose the `.zip` file type, and select **NZip**. You can also right-click a ZIP file and choose **Open with → NZip**. Android exposes NZip in the system Open with picker for supported archive MIME types; the system may remember it as the preferred app after you choose Always.

## Native project

Project: native/NZip.Native/NZip.Native.csproj

Requirements: .NET 11 SDK, .NET MAUI 11 workload, Android SDK for Android builds, and Visual Studio 2026 with MAUI/WinUI support for local Windows development.

## Build

Windows self-contained application: install MAUI workload, then publish the Windows target with RuntimeIdentifierOverride=win-x64, WindowsPackageType=None and WindowsAppSDKSelfContained=true. The GitHub workflow wraps the published files in NZip-Setup-x64.exe.

Android installable development APK: install the maui-android workload and build the net11.0-android target in Debug configuration with AndroidPackageFormat=apk.

## GitHub Actions artifacts

The NZip Native Builds workflow publishes NZip-Setup-x64.exe and NZip-Android.apk. The Android artifact is debug-signed for device testing. A production APK/AAB for Play Store or stable in-place updates should be signed with a private release keystore owned by the publisher.

## Security and attribution

Archive paths are validated before extraction. Solid RAR and 7Z archives are processed sequentially for better extraction performance. NZip is an independent product and does not include WinRAR source code, proprietary artwork or trademarks.
