# NZip — Native Archive Manager

NZip is an offline-first archive utility built as a native application for Windows and Android.

- **Windows Lite:** framework-dependent .NET MAUI/WinUI 3 installer; it uses shared .NET 11 and Windows App SDK runtimes instead of bundling them with NZip. This substantially reduces the installer, but those runtimes must be installed once on the PC.
- **Android Lite:** Release APK for ARM64 devices only. A universal APK can still be built with `-p:NZipAndroidUniversal=true`.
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
- Compact Golden Light archive browser with a classic toolbar and a narrow-screen mobile layout.

RAR is a closed/proprietary archive format. NZip can open and extract RAR/RAR5 files, but it does not create RAR files. For new archives use ZIP or 7Z; use locked 7Z for password protection.

## Lite build notes

The Windows Lite installer is intentionally framework-dependent. It requires the .NET 11 Desktop Runtime (x64) and a compatible Windows App SDK Runtime already installed on the PC. This avoids copying those shared runtimes into every NZip installer. Choose a self-contained build instead when a portable/offline install with no shared runtime prerequisites is more important than download size.

The Android Lite APK targets ARM64 only to avoid packaging unused 32-bit ARM and x64 native libraries. Older 32-bit-only phones require a universal APK built with `-p:NZipAndroidUniversal=true`.

## Native project

Project: `native/NZip.Native/NZip.Native.csproj`

Runtime: .NET MAUI 11, WinUI 3 for Windows, Android native UI. Windows uses the Rust native engine in native/engine for ZIP/ZIP64, solid multi-threaded LZMA2 7Z, TAR/TAR.GZ/TAR.ZST/TAR.BZ2/TAR.XZ, standalone GZIP/Zstandard/BZIP2/XZ, ISO9660/Joliet and CAB extraction. WIM image deployment uses Windows DISM with an elevation prompt. The engine uses bounded streaming buffers, entry/size/dictionary-memory limits, path validation, symlink/reparse-point checks, per-file staging, CRC checks and SHA-256. Android continues to use the SharpCompress compatibility service. Password-protected ZIP/7Z and RAR extraction remain on the compatibility path; RAR creation is not supported.

### Native engine status (Phase 1)

- **Native read:** unencrypted ZIP/ZIP64, 7Z, TAR, TAR.GZ/TAR.ZST/TAR.BZ2/TAR.XZ, standalone GZIP/Zstandard/BZIP2/XZ, CAB and ISO9660/Joliet.
- **Native write:** ZIP64/Deflate ZIP, solid LZMA2 7Z with a CPU-threaded encoder, TAR and compressed TAR variants, standalone Zstandard/BZIP2/XZ.
- **Advanced operations:** `.001/.002` split volumes with a SHA-256 manifest; Reed–Solomon recovery sidecar (8 data + 2 parity shards per stripe) and repair to a separate output file.
- **Windows integration:** ISO mount via Windows PowerShell/DiskImage and WIM apply via elevated DISM; native out-of-process Explorer preview COM handler for ZIP/7Z/TAR/CAB and compressed TAR listings.
- **Integrity:** ZIP CRC32 is checked during extraction/test; 7Z test runs decompression validation; file SHA-256 calculate/compare functions are available.
- **Safety:** bounded streaming buffers; entry/total-size/dictionary-memory limits; path traversal and Windows reserved-name checks; symbolic-link/reparse-point rejection; temporary staging before final file placement.
- **Compatibility path:** encrypted ZIP/7Z, Android and RAR extraction continue through SharpCompress. RAR creation is unsupported.
- **Scope limits:** ISO extraction currently handles ISO9660/Joliet (not UDF/Rock Ridge or multi-extent files). WIM uses DISM image apply, not the Rust extractor. Explorer preview is a text listing, not file-content rendering. These additions still require CI/runtime validation before being called release-ready.

## Build

GitHub Actions workflow: `.github/workflows/native-build.yml`

- Windows x64: self-contained app packaged as `NZip-Setup-x64.exe`; CI runs Rust unit/round-trip tests, builds the native engine DLL and native COM preview handler, and verifies both are packaged for Explorer.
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
