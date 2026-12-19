import type { OpenedArchive, RecentArchiveRecord } from '../types/archive';

const STORAGE_KEY = 'nzip.recentArchives.v1';
const LEGACY_STORAGE_KEY = 'folio.recentArchives.v1';
const THEME_KEY = 'nzip.theme.v1';
const LEGACY_THEME_KEY = 'folio.theme.v1';
const MAX_RECENT = 6;

export function loadRecentArchives(): RecentArchiveRecord[] {
  try {
    const raw = window.localStorage.getItem(STORAGE_KEY) ?? window.localStorage.getItem(LEGACY_STORAGE_KEY);
    if (!raw) return [];
    const parsed = JSON.parse(raw);
    if (!Array.isArray(parsed)) return [];
    const valid = parsed.slice(0, MAX_RECENT).filter(
      (item): item is RecentArchiveRecord =>
        item &&
        typeof item.fileName === 'string' &&
        typeof item.format === 'string' &&
        typeof item.fileSize === 'number' &&
        typeof item.fileCount === 'number' &&
        typeof item.openedAt === 'number'
    );
    if (valid.length && !window.localStorage.getItem(STORAGE_KEY)) {
      window.localStorage.setItem(STORAGE_KEY, JSON.stringify(valid));
    }
    return valid;
  } catch {
    return [];
  }
}

export function saveRecentArchive(archive: OpenedArchive): RecentArchiveRecord[] {
  const existing = loadRecentArchives().filter(
    (item) => !(item.fileName === archive.fileName && item.fileSize === archive.fileSize)
  );
  const next: RecentArchiveRecord[] = [
    {
      id: archive.id,
      fileName: archive.fileName,
      format: archive.format,
      fileSize: archive.fileSize,
      fileCount: archive.fileCount,
      openedAt: Date.now(),
    },
    ...existing,
  ].slice(0, MAX_RECENT);

  try {
    window.localStorage.setItem(STORAGE_KEY, JSON.stringify(next));
  } catch {
    // Ignore storage quota errors cleanly.
  }
  return next;
}

export function clearRecentArchives(): void {
  try {
    window.localStorage.removeItem(STORAGE_KEY);
  } catch {
    // Ignore storage errors cleanly.
  }
}

export function loadSavedTheme(): 'light' | 'dark' {
  try {
    const saved = window.localStorage.getItem(THEME_KEY) ?? window.localStorage.getItem(LEGACY_THEME_KEY);
    if (saved === 'dark' || saved === 'light') return saved;
  } catch {
    // Fall back to the low-glare dark workspace.
  }
  return 'dark';
}

export function saveTheme(theme: 'light' | 'dark'): void {
  try {
    window.localStorage.setItem(THEME_KEY, theme);
  } catch {
    // Ignore storage errors cleanly.
  }
}
