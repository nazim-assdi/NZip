export type ArchiveFormat = 'RAR' | 'RAR5' | 'ZIP' | 'TAR' | 'TAR.GZ' | 'GZIP' | '7Z' | 'UNKNOWN';

export type FileCategory =
  | 'folder'
  | 'document'
  | 'spreadsheet'
  | 'image'
  | 'code'
  | 'media'
  | 'archive'
  | 'binary';

export type SortField = 'name' | 'type' | 'size' | 'packedSize' | 'modified';
export type SortDirection = 'asc' | 'desc';
export type ViewMode = 'folders' | 'flat';
export type AppSection = 'open' | 'create';
export type CompressionLevel = 'store' | 'balanced' | 'maximum';

export interface ArchiveEntry {
  /** Normalized, Zip-Slip-sanitized forward-slash path (no leading slash). */
  path: string;
  /** Original path as recorded in the archive header (for lazy lookup). */
  rawName: string;
  /** Base filename or folder name. */
  name: string;
  isDirectory: boolean;
  /** Uncompressed size in bytes. */
  size: number;
  /** Compressed size in bytes (when reported by the archive format). */
  packedSize: number | null;
  modified: Date | null;
  encrypted: boolean;
  crcHex: string | null;
  method: string | null;
  category: FileCategory;
  /** Optional in-memory bytes for fast small-file formats (TAR/GZIP/RAR extracted). */
  cachedBytes?: Uint8Array;
}

export interface BrowserRow {
  id: string;
  path: string;
  name: string;
  isDirectory: boolean;
  category: FileCategory;
  size: number;
  packedSize: number | null;
  modified: Date | null;
  encrypted: boolean;
  itemCount?: number;
  entry?: ArchiveEntry;
}

export interface OpenedArchive {
  id: string;
  fileName: string;
  format: ArchiveFormat;
  fileSize: number;
  totalUncompressedSize: number;
  totalPackedSize: number;
  fileCount: number;
  folderCount: number;
  isEncrypted: boolean;
  comment: string | null;
  entries: ArchiveEntry[];
  /** Lazy extractor that reads a single file entry into a Uint8Array. */
  getEntryBytes: (entry: ArchiveEntry) => Promise<Uint8Array>;
}

export interface RecentArchiveRecord {
  id: string;
  fileName: string;
  format: ArchiveFormat;
  fileSize: number;
  fileCount: number;
  openedAt: number;
}

export interface QueuedSourceFile {
  id: string;
  file: File;
  relativePath: string;
}

export class PasswordRequiredError extends Error {
  readonly isWrongPassword: boolean;

  constructor(message: string, isWrongPassword = false) {
    super(message);
    this.name = 'PasswordRequiredError';
    this.isWrongPassword = isWrongPassword;
  }
}

export class UnsupportedArchiveError extends Error {
  constructor(message: string) {
    super(message);
    this.name = 'UnsupportedArchiveError';
  }
}
