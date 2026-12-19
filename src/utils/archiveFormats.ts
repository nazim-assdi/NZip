import type { ArchiveFormat } from '../types/archive';

const RAR4_MAGIC = [0x52, 0x61, 0x72, 0x21, 0x1a, 0x07, 0x00];
const RAR5_MAGIC = [0x52, 0x61, 0x72, 0x21, 0x1a, 0x07, 0x01, 0x00];
const SEVEN_Z_MAGIC = [0x37, 0x7a, 0xbc, 0xaf, 0x27, 0x1c];

function startsWithBytes(data: Uint8Array, signature: number[]): boolean {
  if (data.length < signature.length) return false;
  for (let i = 0; i < signature.length; i++) {
    if (data[i] !== signature[i]) return false;
  }
  return true;
}

function hasUstarMagic(data: Uint8Array): boolean {
  if (data.length < 263) return false;
  const magic = String.fromCharCode(data[257], data[258], data[259], data[260], data[261]);
  return magic === 'ustar';
}

/**
 * Detects archive format via magic bytes first, then filename extension fallback.
 * Recognizes RAR4, RAR5, ZIP, GZIP/TAR.GZ, TAR, and 7Z.
 */
export function detectArchiveFormat(bytes: Uint8Array, fileName: string): ArchiveFormat {
  const lower = fileName.toLowerCase();

  if (startsWithBytes(bytes, RAR5_MAGIC)) return 'RAR5';
  if (startsWithBytes(bytes, RAR4_MAGIC)) return 'RAR';

  // ZIP local file header, empty archive, or spanned header
  if (
    bytes.length >= 4 &&
    bytes[0] === 0x50 &&
    bytes[1] === 0x4b &&
    ((bytes[2] === 0x03 && bytes[3] === 0x04) ||
      (bytes[2] === 0x05 && bytes[3] === 0x06) ||
      (bytes[2] === 0x07 && bytes[3] === 0x08))
  ) {
    return 'ZIP';
  }

  // GZIP magic bytes
  if (bytes.length >= 2 && bytes[0] === 0x1f && bytes[1] === 0x8b) {
    if (lower.endsWith('.tar.gz') || lower.endsWith('.tgz') || lower.endsWith('.taz')) {
      return 'TAR.GZ';
    }
    return 'GZIP';
  }

  // 7-Zip magic bytes
  if (startsWithBytes(bytes, SEVEN_Z_MAGIC)) {
    return '7Z';
  }

  // POSIX/USTAR TAR signature at byte offset 257
  if (hasUstarMagic(bytes)) {
    return 'TAR';
  }

  // Extension fallbacks for unusual headers (e.g. old v7 tar without ustar)
  if (lower.endsWith('.rar')) return 'RAR';
  if (lower.endsWith('.zip') || lower.endsWith('.cbz') || lower.endsWith('.jar') || lower.endsWith('.epub')) return 'ZIP';
  if (lower.endsWith('.tar.gz') || lower.endsWith('.tgz')) return 'TAR.GZ';
  if (lower.endsWith('.tar')) return 'TAR';
  if (lower.endsWith('.gz')) return 'GZIP';
  if (lower.endsWith('.7z')) return '7Z';

  return 'UNKNOWN';
}

export function isSupportedExtension(fileName: string): boolean {
  const lower = fileName.toLowerCase();
  return (
    lower.endsWith('.rar') ||
    lower.endsWith('.zip') ||
    lower.endsWith('.tar') ||
    lower.endsWith('.tar.gz') ||
    lower.endsWith('.tgz') ||
    lower.endsWith('.gz') ||
    lower.endsWith('.cbz') ||
    lower.endsWith('.jar') ||
    lower.endsWith('.epub')
  );
}
