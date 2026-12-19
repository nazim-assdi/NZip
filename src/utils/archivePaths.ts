import type { ArchiveEntry, BrowserRow } from '../types/archive';

/**
 * Normalizes an archive entry path and neutralizes Zip-Slip traversal attempts
 * (drive letters, leading slashes, backslashes, `..` segments, null bytes).
 */
export function sanitizeArchivePath(rawPath: string): string {
  const withoutNulls = rawPath.replace(/\0/g, '');
  const unified = withoutNulls.replace(/\\/g, '/').replace(/^[a-zA-Z]:/, '');
  const segments = unified.split('/');
  const safeSegments: string[] = [];

  for (const segment of segments) {
    const trimmed = segment.trim();
    if (!trimmed || trimmed === '.') {
      continue;
    }
    if (trimmed === '..') {
      if (safeSegments.length > 0) {
        safeSegments.pop();
      }
      continue;
    }
    safeSegments.push(segment);
  }

  return safeSegments.join('/');
}

/**
 * Returns the final path segment (file or folder name).
 */
export function getBaseName(path: string): string {
  const cleaned = path.replace(/\/+$/, '');
  if (!cleaned) return '';
  const idx = cleaned.lastIndexOf('/');
  return idx === -1 ? cleaned : cleaned.slice(idx + 1);
}

/**
 * Returns the lowercase file extension without the leading dot, or empty string.
 */
export function getExtension(filename: string): string {
  const base = getBaseName(filename);
  const idx = base.lastIndexOf('.');
  if (idx <= 0 || idx === base.length - 1) return '';
  return base.slice(idx + 1).toLowerCase();
}

/**
 * Returns the immediate parent folder path, or '' for root level.
 */
export function getParentPath(path: string): string {
  const cleaned = path.replace(/\/+$/, '');
  const idx = cleaned.lastIndexOf('/');
  return idx === -1 ? '' : cleaned.slice(0, idx);
}

export interface BreadcrumbItem {
  label: string;
  path: string;
}

/**
 * Builds breadcrumb trail from root archive label down to currentFolder.
 */
export function getBreadcrumbs(rootLabel: string, currentFolder: string): BreadcrumbItem[] {
  const crumbs: BreadcrumbItem[] = [{ label: rootLabel, path: '' }];
  const normalized = sanitizeArchivePath(currentFolder);
  if (!normalized) return crumbs;

  const parts = normalized.split('/');
  let acc = '';
  for (const part of parts) {
    acc = acc ? `${acc}/${part}` : part;
    crumbs.push({ label: part, path: acc });
  }
  return crumbs;
}

/**
 * Builds the immediate directory listing (synthesizing implicit folders) for
 * hierarchical browsing inside `currentFolder`.
 */
export function buildFolderRows(entries: ArchiveEntry[], currentFolder: string): BrowserRow[] {
  const prefix = sanitizeArchivePath(currentFolder);
  const prefixWithSlash = prefix ? `${prefix}/` : '';

  const folderAgg = new Map<
    string,
    {
      name: string;
      path: string;
      size: number;
      packedSize: number;
      hasPacked: boolean;
      itemCount: number;
      modified: Date | null;
      encrypted: boolean;
    }
  >();

  const files: BrowserRow[] = [];

  for (const entry of entries) {
    if (!entry.path) continue;
    if (prefixWithSlash && !entry.path.startsWith(prefixWithSlash)) {
      continue;
    }

    const remainder = prefixWithSlash ? entry.path.slice(prefixWithSlash.length) : entry.path;
    if (!remainder) continue;

    const slashIndex = remainder.indexOf('/');

    if (entry.isDirectory) {
      const folderName = slashIndex === -1 ? remainder : remainder.slice(0, slashIndex);
      const folderPath = prefixWithSlash ? `${prefixWithSlash}${folderName}` : folderName;
      if (!folderAgg.has(folderPath)) {
        folderAgg.set(folderPath, {
          name: folderName,
          path: folderPath,
          size: 0,
          packedSize: 0,
          hasPacked: false,
          itemCount: 0,
          modified: entry.modified,
          encrypted: entry.encrypted,
        });
      }
      continue;
    }

    if (slashIndex !== -1) {
      const folderName = remainder.slice(0, slashIndex);
      const folderPath = prefixWithSlash ? `${prefixWithSlash}${folderName}` : folderName;
      const existing = folderAgg.get(folderPath) ?? {
        name: folderName,
        path: folderPath,
        size: 0,
        packedSize: 0,
        hasPacked: false,
        itemCount: 0,
        modified: null,
        encrypted: false,
      };
      existing.size += entry.size;
      if (entry.packedSize !== null) {
        existing.packedSize += entry.packedSize;
        existing.hasPacked = true;
      }
      existing.itemCount += 1;
      existing.encrypted = existing.encrypted || entry.encrypted;
      if (entry.modified && (!existing.modified || entry.modified > existing.modified)) {
        existing.modified = entry.modified;
      }
      folderAgg.set(folderPath, existing);
    } else {
      files.push({
        id: `file:${entry.path}`,
        path: entry.path,
        name: entry.name,
        isDirectory: false,
        category: entry.category,
        size: entry.size,
        packedSize: entry.packedSize,
        modified: entry.modified,
        encrypted: entry.encrypted,
        entry,
      });
    }
  }

  const folders: BrowserRow[] = Array.from(folderAgg.values()).map((folder) => ({
    id: `dir:${folder.path}`,
    path: folder.path,
    name: folder.name,
    isDirectory: true,
    category: 'folder',
    size: folder.size,
    packedSize: folder.hasPacked ? folder.packedSize : null,
    modified: folder.modified,
    encrypted: folder.encrypted,
    itemCount: folder.itemCount,
  }));

  return [...folders, ...files];
}

/**
 * Returns a flat list of file rows across all subfolders.
 */
export function buildFlatRows(entries: ArchiveEntry[]): BrowserRow[] {
  return entries
    .filter((entry) => !entry.isDirectory && Boolean(entry.path))
    .map((entry) => ({
      id: `file:${entry.path}`,
      path: entry.path,
      name: entry.name,
      isDirectory: false,
      category: entry.category,
      size: entry.size,
      packedSize: entry.packedSize,
      modified: entry.modified,
      encrypted: entry.encrypted,
      entry,
    }));
}

/**
 * Detects whether an entry path belongs inside a given folder path (exact or nested).
 */
export function isPathInsideFolder(entryPath: string, folderPath: string): boolean {
  const normEntry = sanitizeArchivePath(entryPath);
  const normFolder = sanitizeArchivePath(folderPath);
  if (!normFolder) return true;
  return normEntry === normFolder || normEntry.startsWith(`${normFolder}/`);
}
