# NZip

A focused, privacy-first archive manager for opening, browsing, previewing, creating and extracting archives.

## What it does

- **Open and inspect:** RAR4, RAR5, ZIP, TAR, TAR.GZ / TGZ and GZIP.
- **Create archives:** standard ZIP files with Store, Balanced and Maximum compression.
- **Extract files:** every extraction creates a standard ZIP download, including selected files and preserved empty folders. No folder picker or browser-specific extraction path is used.
- **Browse comfortably:** folder navigation, search, file-type filters, sortable columns, multi-selection and file previews.
- **Encrypted RAR:** password prompt and local extraction support.
- **Offline and private by design:** after the first successful production app load and service-worker installation, the app shell and local RAR decoder are cached for offline use. Archive data is processed on-device and is never uploaded.

## Format notes

NZip currently creates **ZIP** archives only. It can read and extract the formats listed above. **7Z is not supported yet** and is intentionally not shown as a supported format.

ZIP encryption and some advanced archive features are not currently supported. A successful archive listing does not guarantee that every file inside a damaged or unusual archive can be extracted.

## Run locally

Requirements: Node.js 22.12 or later.

```bash
npm install
npm run dev
```

Open the local URL printed by Vite.

## Verify the project

```bash
npm run check
```

This runs the TypeScript check, archive utility tests and production build.

## Privacy

Recent activity stores archive metadata (name, format, file size, file count and opened time) in local browser storage. It does not store archive contents. Theme preference is also stored locally. The production service worker caches the app shell and local decoder after the first visit. ZIP compression and extraction use the CPU-based JSZip DEFLATE engine; GPU acceleration is not currently implemented. WebGPU is not used for archive compression.
