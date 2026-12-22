# NZip — Native Archive Manager

NZip is an offline-first archive utility built as a native application for Windows and Android.

- **Windows:** .NET MAUI with native WinUI 3 controls; the Windows installer contains a self-contained desktop application.
- **Android:** native Android app built from the same .NET MAUI codebase.
- **No browser engine:** no React/Vite frontend, Chromium, Electron, WebView, or browser shell.
- **Local-only:** archive reading, creation, encryption, and extraction happen on the device. NZip does not upload files or call cloud/AI services.

## Core features

- Open and browse ZIP, RAR/RAR5, 7Z, TAR, GZIP, BZIP2 and XZ archives.
- Extract all, selected files, a single file, or one folder only.
- Safe path validation prevents archive entries from escaping the chosen destination.
- Test archives by decompressing their readable entries and validating available checksums.
- Create ZIP and 7Z archives from selected files or entire folders, preserving relative folder paths.
- Create password-protected **ZIP (WinZip AES-256)** and **7Z AES-256** archives. 7Z can also encrypt its header/file names.
- Windows right-click menu on archive entries: open/preview, extract only this item/folder, extract here, compress to ZIP/7Z, or create a locked 7Z.
- Windows File Explorer folder right-click verbs: Compress to ZIP, Compress to 7Z, Compress & Lock to ZIP, and Compress & Lock to 7Z.
- Android file-manager “Open with” support for common archive types.
- Warm dark, eye-comfort interface that adapts to narrow phone screens.

RAR is a closed/proprietary archive format. NZip can open and extract RAR/RAR5 files, but it does not create RAR files. For new archives use ZIP or 7Z; use locked 7Z for password protection.

## Native project

Project: `native/NZip.Native/NZip.Native.csproj`

Runtime: .NET MAUI 11, WinUI 3 for Windows, Android native UI. Windows uses the Rust native engine in native/engine for unencrypted ZIP and 7Z extraction, ZIP/7Z creation, TAR/TAR.GZ/TAR.ZST creation and extraction, and standalone GZIP/Zstandard decompression and Zstandard compression. The engine uses bounded streaming buffers, extraction size/entry limits, path validation, symlink/reparse-point checks, per-file temporary staging and CRC validation. Android continues to use the SharpCompress compatibility service. Password-protected ZIP/7Z operations remain on SharpCompress so existing AES-256 and 7Z header-encryption behavior stays intact. RAR extraction remains on the compatibility path; RAR creation is not supported.

### Native engine status (Phase 1)

- **Native read:** unencrypted ZIP, 7Z, TAR, TAR.GZ, TAR.ZST, standalone GZIP and Zstandard.
- **Native write:** ZIP64/Deflate ZIP, LZMA2 7Z, TAR, TAR.GZ, TAR.ZST and standalone Zstandard.
- **Integrity:** ZIP entry CRC32 is checked during extraction and archive test; 7Z test runs a full decompression validation; file SHA-256 calculate/compare functions are exposed through ArchiveService.
- **Safety:** 1 MiB streaming buffers; entry/total-size/dictionary-memory limits; path traversal and Windows reserved-name checks; symbolic-link/reparse-point rejection; staging before final file placement.
- **Compatibility path:** encrypted ZIP/7Z, Android, RAR and unsupported archive types continue through SharpCompress. RAR is extraction-only.
- **Still pending:** native BZIP2/XZ and ISO/CAB/WIM adapters, solid 7Z mode, parallel compression, multi-volume archives, recovery records, SFX and Explorer preview handler. These are not claimed as current features.

## Build

GitHub Actions workflow: `.github/workflows/native-build.yml`

- Windows x64: self-contained app packaged as `NZip-Setup-x64.exe`; CI runs Rust unit/round-trip tests, builds the native engine DLL, and verifies it is packaged beside the app.
- Android: debug-signed installable APK, including ARM32, ARM64 and x64 ABIs. The Android app remains on the existing SharpCompress path while the Windows native engine is phased in.

The Windows installer registers NZip as an available archive handler. Windows still requires the user to select NZip as the default app in Default Apps settings; the installer does not override another app's preference.

## Security notes

- Extraction validates every archive path and prevents path traversal.
- Password-protected 7Z archives use AES-256 and hide the file listing/header.
- Passwords are held in memory only for the active operation; they are not stored or transmitted.
- NZip is an independent implementation and does not include WinRAR source code, proprietary artwork, or trademarks.


## Development

- Rust engine tests: `cargo test --manifest-path native/engine/Cargo.toml`
- Windows engine build: `cargo build --manifest-path native/engine/Cargo.toml --release --target x86_64-pc-windows-msvc`
- The Windows workflow packages `nzip_engine.dll` into the application publish folder. If a developer runs the MAUI project without that DLL, the app falls back to SharpCompress.
