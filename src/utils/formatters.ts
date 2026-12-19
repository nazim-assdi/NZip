import type { BrowserRow, FileCategory, SortDirection, SortField } from '../types/archive';
import { getExtension } from './archivePaths';

const IMAGE_EXTS = new Set(['png', 'jpg', 'jpeg', 'gif', 'webp', 'svg', 'bmp', 'ico', 'avif']);
const DOC_EXTS = new Set(['pdf', 'doc', 'docx', 'odt', 'rtf', 'txt', 'md', 'markdown', 'log']);
const SPREADSHEET_EXTS = new Set(['csv', 'tsv', 'xls', 'xlsx', 'ods']);
const CODE_EXTS = new Set([
  'js', 'mjs', 'cjs', 'ts', 'tsx', 'jsx', 'json', 'yaml', 'yml', 'toml', 'xml', 'html', 'htm',
  'css', 'scss', 'sass', 'less', 'sql', 'sh', 'bash', 'zsh', 'py', 'rb', 'go', 'rs', 'java',
  'c', 'cc', 'cpp', 'h', 'hpp', 'cs', 'php', 'swift', 'kt', 'ini', 'conf', 'cfg', 'env', 'gitignore',
]);
const AUDIO_EXTS = new Set(['mp3', 'wav', 'ogg', 'm4a', 'flac', 'aac']);
const VIDEO_EXTS = new Set(['mp4', 'webm', 'mov', 'mkv', 'avi', 'm4v']);
const ARCHIVE_EXTS = new Set(['rar', 'zip', 'tar', 'gz', 'tgz', '7z', 'bz2', 'xz', 'jar', 'cbz']);

export function formatBytes(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes < 0) return '—';
  if (bytes === 0) return '0 B';
  const units = ['B', 'KB', 'MB', 'GB', 'TB'];
  const exponent = Math.min(Math.floor(Math.log(bytes) / Math.log(1024)), units.length - 1);
  const value = bytes / Math.pow(1024, exponent);
  if (exponent === 0) return `${bytes} B`;
  return `${value >= 100 ? value.toFixed(0) : value >= 10 ? value.toFixed(1) : value.toFixed(2)} ${units[exponent]}`;
}

export function calculateSavingsPercent(uncompressed: number, packed: number | null): number | null {
  if (packed === null || uncompressed <= 0 || packed < 0) return null;
  const pct = Math.round(((uncompressed - packed) / uncompressed) * 100);
  return pct;
}

export function formatShortDate(date: Date | null): string {
  if (!date || Number.isNaN(date.getTime())) return '—';
  return new Intl.DateTimeFormat('en-US', {
    year: 'numeric',
    month: 'short',
    day: 'numeric',
  }).format(date);
}

export function formatDateTime(timestamp: number): string {
  const date = new Date(timestamp);
  if (Number.isNaN(date.getTime())) return '—';
  return new Intl.DateTimeFormat('en-US', {
    month: 'short',
    day: 'numeric',
    hour: 'numeric',
    minute: '2-digit',
  }).format(date);
}

export function classifyFile(filename: string, isDirectory: boolean): FileCategory {
  if (isDirectory) return 'folder';
  const ext = getExtension(filename);
  if (IMAGE_EXTS.has(ext)) return 'image';
  if (SPREADSHEET_EXTS.has(ext)) return 'spreadsheet';
  if (DOC_EXTS.has(ext)) return 'document';
  if (CODE_EXTS.has(ext)) return 'code';
  if (AUDIO_EXTS.has(ext) || VIDEO_EXTS.has(ext)) return 'media';
  if (ARCHIVE_EXTS.has(ext)) return 'archive';
  return 'binary';
}

export function getTypeLabel(filename: string, isDirectory: boolean): string {
  if (isDirectory) return 'Folder';
  const ext = getExtension(filename);
  if (!ext) return 'File';
  return ext.toUpperCase();
}

export function isImageFile(filename: string): boolean {
  return IMAGE_EXTS.has(getExtension(filename));
}

export function isAudioFile(filename: string): boolean {
  return AUDIO_EXTS.has(getExtension(filename));
}

export function isVideoFile(filename: string): boolean {
  return VIDEO_EXTS.has(getExtension(filename));
}

export function isPdfFile(filename: string): boolean {
  return getExtension(filename) === 'pdf';
}

export function isCsvFile(filename: string): boolean {
  const ext = getExtension(filename);
  return ext === 'csv' || ext === 'tsv';
}

export function isTextFile(filename: string): boolean {
  const ext = getExtension(filename);
  if (CODE_EXTS.has(ext) || ext === 'txt' || ext === 'md' || ext === 'markdown' || ext === 'log' || ext === 'csv' || ext === 'tsv' || ext === 'svg') {
    return true;
  }
  const lower = filename.toLowerCase();
  return lower === 'readme' || lower === 'license' || lower === 'makefile' || lower.endsWith('/readme') || lower.endsWith('/license');
}

export function getMimeType(filename: string): string {
  const ext = getExtension(filename);
  const map: Record<string, string> = {
    png: 'image/png',
    jpg: 'image/jpeg',
    jpeg: 'image/jpeg',
    gif: 'image/gif',
    webp: 'image/webp',
    svg: 'image/svg+xml',
    bmp: 'image/bmp',
    ico: 'image/x-icon',
    avif: 'image/avif',
    pdf: 'application/pdf',
    txt: 'text/plain;charset=utf-8',
    md: 'text/markdown;charset=utf-8',
    csv: 'text/csv;charset=utf-8',
    tsv: 'text/tab-separated-values;charset=utf-8',
    json: 'application/json;charset=utf-8',
    xml: 'application/xml;charset=utf-8',
    html: 'text/html;charset=utf-8',
    css: 'text/css;charset=utf-8',
    js: 'text/javascript;charset=utf-8',
    ts: 'text/plain;charset=utf-8',
    mp3: 'audio/mpeg',
    wav: 'audio/wav',
    ogg: 'audio/ogg',
    m4a: 'audio/mp4',
    flac: 'audio/flac',
    aac: 'audio/aac',
    mp4: 'video/mp4',
    webm: 'video/webm',
    mov: 'video/quicktime',
    m4v: 'video/mp4',
    zip: 'application/zip',
    rar: 'application/vnd.rar',
  };
  return map[ext] ?? 'application/octet-stream';
}

export function sortBrowserRows(
  rows: BrowserRow[],
  field: SortField,
  direction: SortDirection
): BrowserRow[] {
  const factor = direction === 'asc' ? 1 : -1;
  return [...rows].sort((a, b) => {
    // Always keep folders grouped before files for clean desktop-style scanning.
    if (a.isDirectory !== b.isDirectory) {
      return a.isDirectory ? -1 : 1;
    }
    switch (field) {
      case 'name':
        return a.name.localeCompare(b.name, undefined, { numeric: true, sensitivity: 'base' }) * factor;
      case 'type': {
        const typeA = getTypeLabel(a.name, a.isDirectory);
        const typeB = getTypeLabel(b.name, b.isDirectory);
        const cmp = typeA.localeCompare(typeB) * factor;
        return cmp !== 0 ? cmp : a.name.localeCompare(b.name, undefined, { numeric: true });
      }
      case 'size':
        return (a.size - b.size) * factor;
      case 'packedSize':
        return ((a.packedSize ?? -1) - (b.packedSize ?? -1)) * factor;
      case 'modified': {
        const tA = a.modified ? a.modified.getTime() : 0;
        const tB = b.modified ? b.modified.getTime() : 0;
        return (tA - tB) * factor;
      }
    }
  });
}

/**
 * Lightweight RFC-4180 aware CSV/TSV parser for table previews.
 */
export function parseDelimitedText(text: string, delimiter = ',', maxRows = 60): string[][] {
  const rows: string[][] = [];
  let row: string[] = [];
  let cell = '';
  let inQuotes = false;

  for (let i = 0; i < text.length; i++) {
    const ch = text[i];
    const next = text[i + 1];

    if (inQuotes) {
      if (ch === '"' && next === '"') {
        cell += '"';
        i++;
      } else if (ch === '"') {
        inQuotes = false;
      } else {
        cell += ch;
      }
    } else if (ch === '"') {
      inQuotes = true;
    } else if (ch === delimiter) {
      row.push(cell.trim());
      cell = '';
    } else if (ch === '\r' && next === '\n') {
      row.push(cell.trim());
      if (row.some((c) => c.length > 0)) rows.push(row);
      row = [];
      cell = '';
      i++;
      if (rows.length >= maxRows) return rows;
    } else if (ch === '\n' || ch === '\r') {
      row.push(cell.trim());
      if (row.some((c) => c.length > 0)) rows.push(row);
      row = [];
      cell = '';
      if (rows.length >= maxRows) return rows;
    } else {
      cell += ch;
    }
  }

  row.push(cell.trim());
  if (row.some((c) => c.length > 0) && rows.length < maxRows) {
    rows.push(row);
  }
  return rows;
}

/**
 * Safely computes SHA-256 hex digest using Web Crypto API.
 */
export async function computeSha256Hex(data: Uint8Array): Promise<string> {
  const copied = new Uint8Array(data.byteLength);
  copied.set(data);
  const digest = await crypto.subtle.digest('SHA-256', copied.buffer);
  const bytes = new Uint8Array(digest);
  return Array.from(bytes)
    .map((b) => b.toString(16).padStart(2, '0'))
    .join('');
}

/**
 * Returns true if the first 2KB of data appears to be printable UTF-8 text rather than binary.
 */
export function looksLikeText(bytes: Uint8Array): boolean {
  const sampleLen = Math.min(bytes.length, 2048);
  if (sampleLen === 0) return true;
  let suspicious = 0;
  for (let i = 0; i < sampleLen; i++) {
    const b = bytes[i];
    if (b === 0) return false;
    if (b < 0x09 || (b > 0x0d && b < 0x20)) {
      suspicious++;
    }
  }
  return suspicious / sampleLen < 0.05;
}
