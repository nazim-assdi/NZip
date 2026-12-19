# NZip

A focused, privacy-first archive manager for opening, browsing, previewing, creating and extracting archives.

## What it does

- **Open and inspect:** RAR4, RAR5, ZIP, TAR, TAR.GZ / TGZ and GZIP.
- **Create archives:** standard ZIP files with Store, Balanced and Maximum compression.
- **Extract files:** choose a destination folder in Chromium-based browsers that support the File System Access API. Other browsers receive a ZIP download fallback.
- **Browse comfortably:** folder navigation, search, file-type filters, sortable columns, multi-selection and file previews.
- **Encrypted RAR:** password prompt and local extraction support.
- **Private by design:** archive data is processed in the browser; NZip does not upload selected files to a server.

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

Recent activity stores archive metadata (name, format, file size, file count and opened time) in local browser storage. It does not store archive contents. Theme preference is also stored locally.
