import JSZip from 'jszip';
import { createExtractorFromData, UnrarError, type FileHeader } from 'node-unrar-js';
import {
  PasswordRequiredError,
  UnsupportedArchiveError,
  type ArchiveEntry,
  type CompressionLevel,
  type OpenedArchive,
  type QueuedSourceFile,
} from '../types/archive';
import { detectArchiveFormat } from './archiveFormats';
import { getBaseName, sanitizeArchivePath } from './archivePaths';
import { classifyFile, getMimeType } from './formatters';
import { parseTarBuffer } from './tarParser';

let cachedWasmBinary: Promise<ArrayBuffer> | null = null;

function getUnrarWasmBinary(): Promise<ArrayBuffer> {
  if (!cachedWasmBinary) {
    cachedWasmBinary = fetch('/unrar.wasm').then(async (res) => {
      if (!res.ok) {
        cachedWasmBinary = null;
        throw new Error('Unable to load the RAR decoder module (/unrar.wasm).');
      }
      return res.arrayBuffer();
    });
  }
  return cachedWasmBinary;
}

function summarizeEntries(entries: ArchiveEntry[], archiveFileSize: number) {
  let fileCount = 0;
  let folderCount = 0;
  let totalUncompressedSize = 0;
  let totalPackedSize = 0;
  let hasPackedSum = false;
  let isEncrypted = false;

  for (const entry of entries) {
    if (entry.encrypted) isEncrypted = true;
    if (entry.isDirectory) {
      folderCount += 1;
    } else {
      fileCount += 1;
      totalUncompressedSize += entry.size;
      if (entry.packedSize !== null) {
        totalPackedSize += entry.packedSize;
        hasPackedSum = true;
      }
    }
  }

  return {
    fileCount,
    folderCount,
    totalUncompressedSize,
    totalPackedSize: hasPackedSum ? totalPackedSize : archiveFileSize,
    isEncrypted,
  };
}

function generateId(): string {
  return `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 9)}`;
}

function isUnrarPasswordError(err: unknown): { match: boolean; wrong: boolean } {
  if (err instanceof UnrarError) {
    if (err.reason === 'ERAR_MISSING_PASSWORD') return { match: true, wrong: false };
    if (err.reason === 'ERAR_BAD_PASSWORD') return { match: true, wrong: true };
  }
  if (err && typeof err === 'object' && 'reason' in err) {
    const reason = (err as { reason?: string }).reason;
    if (reason === 'ERAR_MISSING_PASSWORD') return { match: true, wrong: false };
    if (reason === 'ERAR_BAD_PASSWORD') return { match: true, wrong: true };
  }
  return { match: false, wrong: false };
}

function parseRarDate(timeStr: string): Date | null {
  if (!timeStr) return null;
  const parsed = new Date(timeStr);
  return Number.isNaN(parsed.getTime()) ? null : parsed;
}

function formatCrcHex(crc: number | undefined | null): string | null {
  if (typeof crc !== 'number' || !Number.isFinite(crc)) return null;
  return (crc >>> 0).toString(16).toUpperCase().padStart(8, '0');
}

async function openRarArchive(
  arrayBuffer: ArrayBuffer,
  fileName: string,
  fileSize: number,
  format: 'RAR' | 'RAR5',
  password?: string
): Promise<OpenedArchive> {
  const wasmBinary = await getUnrarWasmBinary();
  const dataCopy = arrayBuffer.slice(0);

  let extractor;
  try {
    extractor = await createExtractorFromData({
      wasmBinary: wasmBinary.slice(0),
      data: dataCopy,
      password,
    });
  } catch (err) {
    const pw = isUnrarPasswordError(err);
    if (pw.match) {
      throw new PasswordRequiredError(
        pw.wrong
          ? 'The password you entered is incorrect. Please try again.'
          : 'This RAR archive is password-protected.',
        pw.wrong
      );
    }
    throw err;
  }

  let headers: FileHeader[] = [];
  let comment: string | null = null;
  let headerEncrypted = false;

  try {
    const list = extractor.getFileList();
    comment = list.arcHeader.comment?.trim() || null;
    headerEncrypted = Boolean(list.arcHeader.flags.headerEncrypted);
    headers = [...list.fileHeaders];
  } catch (err) {
    const pw = isUnrarPasswordError(err);
    if (pw.match) {
      throw new PasswordRequiredError(
        pw.wrong
          ? 'The password you entered is incorrect. Please try again.'
          : 'This RAR archive has encrypted headers. Enter the password to view its contents.',
        pw.wrong
      );
    }
    if (err instanceof UnrarError) {
      throw new Error(`Could not read RAR archive (${err.reason}). The file may be corrupted or incomplete.`);
    }
    throw err;
  }

  const entries: ArchiveEntry[] = [];
  const seenPaths = new Set<string>();

  for (const header of headers) {
    const cleanPath = sanitizeArchivePath(header.name);
    if (!cleanPath) continue;
    const dedupeKey = `${header.flags.directory ? 'd' : 'f'}:${cleanPath}`;
    if (seenPaths.has(dedupeKey)) continue;
    seenPaths.add(dedupeKey);

    entries.push({
      path: cleanPath,
      rawName: header.name,
      name: getBaseName(cleanPath),
      isDirectory: header.flags.directory,
      size: header.flags.directory ? 0 : header.unpSize,
      packedSize: header.flags.directory ? 0 : header.packSize,
      modified: parseRarDate(header.time),
      encrypted: Boolean(header.flags.encrypted || headerEncrypted),
      crcHex: header.flags.directory ? null : formatCrcHex(header.crc),
      method: header.method || null,
      category: classifyFile(cleanPath, header.flags.directory),
    });
  }

  const bytesCache = new Map<string, Uint8Array>();

  const getEntryBytes = async (entry: ArchiveEntry): Promise<Uint8Array> => {
    const cached = bytesCache.get(entry.rawName);
    if (cached) return cached;

    const freshExtractor = await createExtractorFromData({
      wasmBinary: wasmBinary.slice(0),
      data: arrayBuffer.slice(0),
      password,
    });

    try {
      const extracted = freshExtractor.extract({ files: [entry.rawName], password });
      for (const item of extracted.files) {
        if (item.extraction && item.fileHeader.name === entry.rawName) {
          const result = new Uint8Array(item.extraction);
          bytesCache.set(entry.rawName, result);
          return result;
        }
      }
      throw new Error(`Could not extract "${entry.name}" from this archive.`);
    } catch (err) {
      const pw = isUnrarPasswordError(err);
      if (pw.match) {
        throw new PasswordRequiredError(
          pw.wrong
            ? 'The password you entered is incorrect. Please try again.'
            : 'Enter the archive password to extract this file.',
          pw.wrong
        );
      }
      throw err;
    }
  };

  const summary = summarizeEntries(entries, fileSize);
  return {
    id: generateId(),
    fileName,
    format,
    fileSize,
    comment,
    entries,
    ...summary,
    isEncrypted: summary.isEncrypted || headerEncrypted,
    getEntryBytes,
  };
}

interface JSZipInternalData {
  compressedSize?: number;
  crc32?: number;
  compression?: { magic?: string };
}

async function openZipArchive(
  arrayBuffer: ArrayBuffer,
  fileName: string,
  fileSize: number
): Promise<OpenedArchive> {
  const zip = await JSZip.loadAsync(arrayBuffer);
  const entries: ArchiveEntry[] = [];
  const seen = new Set<string>();

  zip.forEach((rawPath, zipObj) => {
    // Ignore macOS Finder metadata clutter from root listings only? Keep real files cleanly!
    const cleanPath = sanitizeArchivePath(rawPath);
    if (!cleanPath) return;
    const key = `${zipObj.dir ? 'd' : 'f'}:${cleanPath}`;
    if (seen.has(key)) return;
    seen.add(key);

    const internal = (zipObj as unknown as { _data?: JSZipInternalData })._data;
    const uncompressed = (zipObj as unknown as { _data?: { uncompressedSize?: number } })._data?.uncompressedSize;
    const packed = typeof internal?.compressedSize === 'number' ? internal.compressedSize : null;
    const crc = typeof internal?.crc32 === 'number' ? formatCrcHex(internal.crc32) : null;
    const methodMagic = internal?.compression?.magic;
    const method = zipObj.dir
      ? null
      : methodMagic === '\x00\x00'
      ? 'Stored'
      : 'Deflate';

    entries.push({
      path: cleanPath,
      rawName: rawPath,
      name: getBaseName(cleanPath),
      isDirectory: zipObj.dir,
      size: zipObj.dir ? 0 : (typeof uncompressed === 'number' ? uncompressed : 0),
      packedSize: zipObj.dir ? 0 : packed,
      modified: zipObj.date ?? null,
      encrypted: false,
      crcHex: zipObj.dir ? null : crc,
      method,
      category: classifyFile(cleanPath, zipObj.dir),
    });
  });

  const cache = new Map<string, Uint8Array>();

  const getEntryBytes = async (entry: ArchiveEntry): Promise<Uint8Array> => {
    const cached = cache.get(entry.rawName);
    if (cached) return cached;
    const target = zip.file(entry.rawName);
    if (!target) {
      throw new Error(`Entry "${entry.name}" was not found inside the ZIP archive.`);
    }
    const bytes = await target.async('uint8array');
    entry.size = bytes.byteLength;
    cache.set(entry.rawName, bytes);
    return bytes;
  };

  // For modest ZIPs, populate accurate sizes from central directory (already done when available)
  const summary = summarizeEntries(entries, fileSize);
  return {
    id: generateId(),
    fileName,
    format: 'ZIP',
    fileSize,
    comment: null,
    entries,
    ...summary,
    getEntryBytes,
  };
}

async function decompressGzip(bytes: Uint8Array): Promise<Uint8Array> {
  if (typeof DecompressionStream === 'undefined') {
    throw new UnsupportedArchiveError('This browser does not support native GZIP decompression.');
  }
  const copy = new Uint8Array(bytes.byteLength);
  copy.set(bytes);
  const stream = new Blob([copy.buffer]).stream().pipeThrough(new DecompressionStream('gzip'));
  const buffer = await new Response(stream).arrayBuffer();
  return new Uint8Array(buffer);
}

async function openTarArchive(
  tarBytes: Uint8Array,
  fileName: string,
  fileSize: number,
  format: 'TAR' | 'TAR.GZ'
): Promise<OpenedArchive> {
  const entries = parseTarBuffer(tarBytes);
  const summary = summarizeEntries(entries, fileSize);

  return {
    id: generateId(),
    fileName,
    format,
    fileSize,
    comment: null,
    entries,
    ...summary,
    getEntryBytes: async (entry) => {
      if (entry.cachedBytes) return entry.cachedBytes;
      throw new Error(`Could not read "${entry.name}" from this TAR archive.`);
    },
  };
}

async function openGzipSingleFile(
  gzBytes: Uint8Array,
  fileName: string,
  fileSize: number
): Promise<OpenedArchive> {
  const decompressed = await decompressGzip(gzBytes);

  // If the inner payload is actually a TAR archive, browse it cleanly as TAR.GZ!
  if (detectArchiveFormat(decompressed, fileName.replace(/\.gz$/i, '.tar')) === 'TAR') {
    return openTarArchive(decompressed, fileName, fileSize, 'TAR.GZ');
  }

  const innerName = fileName.replace(/\.gz$/i, '') || 'extracted_file';
  const cleanPath = sanitizeArchivePath(innerName);

  const entry: ArchiveEntry = {
    path: cleanPath,
    rawName: innerName,
    name: getBaseName(cleanPath),
    isDirectory: false,
    size: decompressed.byteLength,
    packedSize: fileSize,
    modified: null,
    encrypted: false,
    crcHex: null,
    method: 'GZIP',
    category: classifyFile(cleanPath, false),
    cachedBytes: decompressed,
  };

  return {
    id: generateId(),
    fileName,
    format: 'GZIP',
    fileSize,
    totalUncompressedSize: decompressed.byteLength,
    totalPackedSize: fileSize,
    fileCount: 1,
    folderCount: 0,
    isEncrypted: false,
    comment: null,
    entries: [entry],
    getEntryBytes: async () => decompressed,
  };
}

/**
 * Opens any supported archive file locally inside the browser.
 * Supports RAR4, RAR5 (including passwords), ZIP, TAR, TAR.GZ / TGZ, and GZIP.
 */
export async function openArchiveFile(
  fileName: string,
  arrayBuffer: ArrayBuffer,
  password?: string
): Promise<OpenedArchive> {
  const bytes = new Uint8Array(arrayBuffer);
  if (bytes.length === 0) {
    throw new Error('This file is empty and cannot be opened as an archive.');
  }

  const format = detectArchiveFormat(bytes, fileName);

  switch (format) {
    case 'RAR':
    case 'RAR5':
      return openRarArchive(arrayBuffer, fileName, bytes.byteLength, format, password);
    case 'ZIP':
      return openZipArchive(arrayBuffer, fileName, bytes.byteLength);
    case 'TAR':
      return openTarArchive(bytes, fileName, bytes.byteLength, 'TAR');
    case 'TAR.GZ': {
      const decompressed = await decompressGzip(bytes);
      return openTarArchive(decompressed, fileName, bytes.byteLength, 'TAR.GZ');
    }
    case 'GZIP':
      return openGzipSingleFile(bytes, fileName, bytes.byteLength);
    case '7Z':
      throw new UnsupportedArchiveError(
        '7-Zip (.7z) archives are not yet supported in this browser engine. Please convert to RAR, ZIP, TAR, or TAR.GZ.'
      );
    default:
      throw new UnsupportedArchiveError(
        `"${fileName}" does not appear to be a supported archive. Folio opens RAR, ZIP, TAR, TAR.GZ, and GZIP files.`
      );
  }
}

function getCompressionOptions(level: CompressionLevel): {
  compression: 'STORE' | 'DEFLATE';
  compressionOptions?: { level: number };
} {
  if (level === 'store') return { compression: 'STORE' };
  if (level === 'maximum') return { compression: 'DEFLATE', compressionOptions: { level: 9 } };
  return { compression: 'DEFLATE', compressionOptions: { level: 6 } };
}

/**
 * Extracts selected entries from an opened archive and packs them into a single
 * clean ZIP download.
 */
export async function exportEntriesAsZip(
  archive: OpenedArchive,
  entries: ArchiveEntry[],
  onProgress?: (percent: number, label: string) => void
): Promise<Blob> {
  const zip = new JSZip();
  const files = entries.filter((e) => !e.isDirectory);
  if (files.length === 0) {
    throw new Error('No files selected to extract.');
  }

  for (let i = 0; i < files.length; i++) {
    const entry = files[i];
    onProgress?.(Math.round(((i + 0.2) / files.length) * 65), `Reading ${entry.name}`);
    const data = await archive.getEntryBytes(entry);
    zip.file(sanitizeArchivePath(entry.path), data);
  }

  onProgress?.(70, 'Packaging archive...');
  const blob = await zip.generateAsync(
    { type: 'blob', compression: 'DEFLATE', compressionOptions: { level: 6 } },
    (metadata) => {
      onProgress?.(70 + Math.round(metadata.percent * 0.3), 'Finalizing ZIP...');
    }
  );
  onProgress?.(100, 'Complete');
  return blob;
}

/**
 * Builds a brand-new ZIP archive from user-queued local files.
 */
export async function createZipFromFiles(
  files: QueuedSourceFile[],
  level: CompressionLevel,
  onProgress?: (percent: number, label: string) => void
): Promise<Blob> {
  if (files.length === 0) {
    throw new Error('Add at least one file before creating an archive.');
  }

  const zip = new JSZip();
  const opts = getCompressionOptions(level);

  for (let i = 0; i < files.length; i++) {
    const item = files[i];
    const safePath = sanitizeArchivePath(item.relativePath || item.file.name);
    onProgress?.(Math.round(((i + 0.2) / files.length) * 45), `Adding ${item.file.name}`);
    const buffer = await item.file.arrayBuffer();
    zip.file(safePath, buffer, opts);
  }

  onProgress?.(50, 'Compressing archive...');
  const blob = await zip.generateAsync(
    { type: 'blob', ...opts },
    (metadata) => {
      onProgress?.(50 + Math.round(metadata.percent * 0.5), 'Compressing archive...');
    }
  );
  onProgress?.(100, 'Ready');
  return blob;
}


interface NZipWritableFile {
  write(data: Uint8Array): Promise<void>;
  close(): Promise<void>;
  abort?: () => Promise<void>;
}

interface NZipFileHandle {
  createWritable(): Promise<NZipWritableFile>;
}

interface NZipDirectoryHandle {
  getDirectoryHandle(name: string, options: { create: boolean }): Promise<NZipDirectoryHandle>;
  getFileHandle(name: string, options: { create: boolean }): Promise<NZipFileHandle>;
}

type NZipPickerWindow = Window & {
  showDirectoryPicker?: (options?: { mode: 'readwrite' }) => Promise<NZipDirectoryHandle>;
};

export function supportsFolderExtraction(): boolean {
  return typeof (window as NZipPickerWindow).showDirectoryPicker === 'function';
}

/**
 * Extracts archive entries into a user-selected folder using the browser's
 * File System Access API. Archive paths are sanitized before any file is written.
 */
export async function extractEntriesToFolder(
  archive: OpenedArchive,
  entries: ArchiveEntry[],
  onProgress?: (percent: number, label: string) => void
): Promise<void> {
  const picker = (window as NZipPickerWindow).showDirectoryPicker;
  if (!picker) {
    throw new UnsupportedArchiveError('Folder extraction is unavailable in this browser.');
  }

  const files = entries.filter((entry) => !entry.isDirectory);
  if (files.length === 0) throw new Error('No files selected to extract.');

  // Call the picker before the first await so the browser can associate it with
  // the user's Extract button click.
  const root = await picker.call(window, { mode: 'readwrite' });

  const ensureDirectory = async (segments: string[]): Promise<NZipDirectoryHandle> => {
    let current = root;
    for (const segment of segments) {
      current = await current.getDirectoryHandle(segment, { create: true });
    }
    return current;
  };

  // Preserve explicitly stored empty directories as well as implicit folders.
  for (const entry of entries.filter((item) => item.isDirectory)) {
    const segments = sanitizeArchivePath(entry.path).split('/').filter(Boolean);
    if (segments.length) await ensureDirectory(segments);
  }

  for (let index = 0; index < files.length; index++) {
    const entry = files[index];
    const safePath = sanitizeArchivePath(entry.path);
    const segments = safePath.split('/').filter(Boolean);
    if (segments.length === 0) continue;

    const fileName = segments.pop()!;
    const parent = await ensureDirectory(segments);
    onProgress?.(Math.round((index / files.length) * 90), `Extracting ${entry.name}`);

    const bytes = await archive.getEntryBytes(entry);
    const fileHandle = await parent.getFileHandle(fileName, { create: true });
    const writable = await fileHandle.createWritable();
    try {
      await writable.write(bytes);
      await writable.close();
    } catch (error) {
      try { await writable.abort?.(); } catch { /* Preserve the original write error. */ }
      throw error;
    }
  }

  onProgress?.(100, 'Extraction complete');
}

export function triggerDownloadBytes(bytes: Uint8Array, fileName: string): void {
  const mime = getMimeType(fileName);
  const copy = new Uint8Array(bytes.byteLength);
  copy.set(bytes);
  const blob = new Blob([copy.buffer], { type: mime });
  triggerDownloadBlob(blob, fileName);
}

export function triggerDownloadBlob(blob: Blob, fileName: string): void {
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.rel = 'noopener';
  document.body.appendChild(link);
  link.click();
  link.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 1500);
}

export function getSuggestedZipName(archiveFileName: string, suffix = ''): string {
  const base = archiveFileName.replace(/\.(rar|tar\.gz|tgz|tar|gz|zip|cbz|jar|epub)$/i, '') || 'archive';
  return suffix ? `${base}_${suffix}.zip` : `${base}.zip`;
}
