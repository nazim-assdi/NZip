import type { ArchiveEntry } from '../types/archive';
import { getBaseName, sanitizeArchivePath } from './archivePaths';
import { classifyFile } from './formatters';

const BLOCK_SIZE = 512;
const textDecoder = new TextDecoder('utf-8', { fatal: false });

function readNullTerminatedString(bytes: Uint8Array, start: number, length: number): string {
  let end = start;
  const max = Math.min(start + length, bytes.length);
  while (end < max && bytes[end] !== 0) {
    end++;
  }
  return textDecoder.decode(bytes.subarray(start, end));
}

function parseOctal(bytes: Uint8Array, start: number, length: number): number {
  const raw = readNullTerminatedString(bytes, start, length).trim();
  if (!raw) return 0;
  const parsed = parseInt(raw, 8);
  return Number.isFinite(parsed) && parsed >= 0 ? parsed : 0;
}

function isZeroBlock(bytes: Uint8Array, offset: number): boolean {
  const end = Math.min(offset + BLOCK_SIZE, bytes.length);
  for (let i = offset; i < end; i++) {
    if (bytes[i] !== 0) return false;
  }
  return true;
}

/**
 * Pure TypeScript POSIX / USTAR / GNU LongName TAR archive parser.
 * Slices file payloads zero-copy when possible.
 */
export function parseTarBuffer(bytes: Uint8Array): ArchiveEntry[] {
  const entries: ArchiveEntry[] = [];
  let offset = 0;
  let pendingLongName: string | null = null;

  while (offset + BLOCK_SIZE <= bytes.length) {
    if (isZeroBlock(bytes, offset)) {
      break;
    }

    const nameField = readNullTerminatedString(bytes, offset, 100);
    const size = parseOctal(bytes, offset + 124, 12);
    const mtimeSeconds = parseOctal(bytes, offset + 136, 12);
    const typeFlagByte = bytes[offset + 156];
    const typeFlag = typeFlagByte === 0 ? '0' : String.fromCharCode(typeFlagByte);
    const prefix = readNullTerminatedString(bytes, offset + 345, 155);

    const dataStart = offset + BLOCK_SIZE;
    const dataEnd = Math.min(dataStart + size, bytes.length);
    const paddedSize = Math.ceil(size / BLOCK_SIZE) * BLOCK_SIZE;

    // GNU LongName extension ('L') holds the real full path for the next entry.
    if (typeFlag === 'L') {
      pendingLongName = textDecoder.decode(bytes.subarray(dataStart, dataEnd)).replace(/\0+$/, '');
      offset = dataStart + paddedSize;
      continue;
    }

    // Skip PAX extended header blocks ('x', 'g')
    if (typeFlag === 'x' || typeFlag === 'g') {
      offset = dataStart + paddedSize;
      continue;
    }

    const rawName = pendingLongName ?? (prefix ? `${prefix}/${nameField}` : nameField);
    pendingLongName = null;

    const cleanPath = sanitizeArchivePath(rawName);
    const isDirectory = typeFlag === '5' || rawName.endsWith('/');

    if (cleanPath && (typeFlag === '0' || typeFlag === '5' || typeFlag === '7')) {
      const payload = isDirectory ? undefined : bytes.subarray(dataStart, dataEnd);
      entries.push({
        path: cleanPath,
        rawName,
        name: getBaseName(cleanPath),
        isDirectory,
        size: isDirectory ? 0 : (payload ? payload.byteLength : size),
        packedSize: isDirectory ? 0 : (payload ? payload.byteLength : size),
        modified: mtimeSeconds > 0 ? new Date(mtimeSeconds * 1000) : null,
        encrypted: false,
        crcHex: null,
        method: 'Stored',
        category: classifyFile(cleanPath, isDirectory),
        cachedBytes: payload,
      });
    }

    offset = dataStart + paddedSize;
  }

  return entries;
}
