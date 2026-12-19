import { useEffect, useMemo, useRef, useState } from 'react';
import {
  ArrowDown,
  ArrowUp,
  ChevronRight,
  CornerLeftUp,
  Download,
  Lock,
  Search,
  X,
} from 'lucide-react';
import type {
  ArchiveEntry,
  BrowserRow,
  FileCategory,
  OpenedArchive,
  SortDirection,
  SortField,
  ViewMode,
} from '../types/archive';
import {
  buildFlatRows,
  buildFolderRows,
  getBreadcrumbs,
  getParentPath,
  isPathInsideFolder,
} from '../utils/archivePaths';
import {
  calculateSavingsPercent,
  formatBytes,
  formatShortDate,
  getTypeLabel,
  sortBrowserRows,
} from '../utils/formatters';
import { FileIcon } from './FileIcon';
import { FilePreviewPanel } from './FilePreviewPanel';

interface ArchiveBrowserProps {
  archive: OpenedArchive;
  onExtractAll: () => void;
  onExtractSelected: (entries: ArchiveEntry[]) => void;
  onDownloadEntry: (entry: ArchiveEntry) => void;
  onCloseArchive: () => void;
  onPasswordNeeded: () => void;
  isBusy: boolean;
}

const FILTER_OPTIONS: Array<{ id: 'all' | FileCategory; label: string }> = [
  { id: 'all', label: 'All' },
  { id: 'document', label: 'Documents' },
  { id: 'spreadsheet', label: 'Spreadsheets' },
  { id: 'image', label: 'Images' },
  { id: 'code', label: 'Code' },
  { id: 'media', label: 'Media' },
  { id: 'archive', label: 'Archives' },
];

export function ArchiveBrowser({
  archive,
  onExtractAll,
  onExtractSelected,
  onDownloadEntry,
  onCloseArchive,
  onPasswordNeeded,
  isBusy,
}: ArchiveBrowserProps) {
  const [currentFolder, setCurrentFolder] = useState('');
  const [viewMode, setViewMode] = useState<ViewMode>('folders');
  const [searchQuery, setSearchQuery] = useState('');
  const [categoryFilter, setCategoryFilter] = useState<'all' | FileCategory>('all');
  const [sortField, setSortField] = useState<SortField>('name');
  const [sortDirection, setSortDirection] = useState<SortDirection>('asc');
  const [selectedPaths, setSelectedPaths] = useState<Set<string>>(new Set());
  const [activeEntry, setActiveEntry] = useState<ArchiveEntry | null>(null);
  const [mobilePreviewOpen, setMobilePreviewOpen] = useState(false);

  const searchInputRef = useRef<HTMLInputElement>(null);

  // Reset navigation state when a different archive is opened.
  useEffect(() => {
    setCurrentFolder('');
    setSearchQuery('');
    setCategoryFilter('all');
    setSelectedPaths(new Set());
    setActiveEntry(null);
    setMobilePreviewOpen(false);
    setViewMode('folders');
  }, [archive.id]);

  // Global browser shortcuts: Ctrl/Cmd+F focuses archive search, Backspace navigates up.
  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      const target = event.target as HTMLElement | null;
      const inInput =
        target &&
        (target.tagName === 'INPUT' || target.tagName === 'TEXTAREA' || target.isContentEditable);

      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'f') {
        event.preventDefault();
        searchInputRef.current?.focus();
      } else if (!inInput && event.key === 'Escape') {
        if (mobilePreviewOpen) {
          setMobilePreviewOpen(false);
        } else if (selectedPaths.size > 0) {
          setSelectedPaths(new Set());
        }
      } else if (!inInput && event.key === 'Backspace' && currentFolder && viewMode === 'folders') {
        event.preventDefault();
        setCurrentFolder(getParentPath(currentFolder));
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [currentFolder, mobilePreviewOpen, selectedPaths.size, viewMode]);

  const isFiltering = Boolean(searchQuery.trim()) || categoryFilter !== 'all';

  const visibleRows = useMemo(() => {
    const base =
      viewMode === 'flat' || isFiltering
        ? buildFlatRows(archive.entries)
        : buildFolderRows(archive.entries, currentFolder);

    const query = searchQuery.trim().toLowerCase();
    const filtered = base.filter((row) => {
      if (categoryFilter !== 'all' && row.category !== categoryFilter) {
        return false;
      }
      if (query) {
        return (
          row.name.toLowerCase().includes(query) || row.path.toLowerCase().includes(query)
        );
      }
      return true;
    });

    return sortBrowserRows(filtered, sortField, sortDirection);
  }, [archive.entries, categoryFilter, currentFolder, isFiltering, searchQuery, sortDirection, sortField, viewMode]);

  const breadcrumbs = useMemo(
    () => getBreadcrumbs(archive.fileName, currentFolder),
    [archive.fileName, currentFolder]
  );

  // Resolve checked rows (including nested files inside checked folders) to real file entries.
  const selectedEntries = useMemo(() => {
    if (selectedPaths.size === 0) return [];
    const matched = new Map<string, ArchiveEntry>();
    for (const entry of archive.entries) {
      if (entry.isDirectory) continue;
      for (const selected of selectedPaths) {
        if (isPathInsideFolder(entry.path, selected)) {
          matched.set(entry.path, entry);
          break;
        }
      }
    }
    return Array.from(matched.values());
  }, [archive.entries, selectedPaths]);

  const selectedBytesTotal = useMemo(
    () => selectedEntries.reduce((sum, item) => sum + item.size, 0),
    [selectedEntries]
  );

  const savingsPct = calculateSavingsPercent(archive.totalUncompressedSize, archive.fileSize);

  const allVisibleSelected =
    visibleRows.length > 0 && visibleRows.every((row) => selectedPaths.has(row.path));

  const handleToggleSort = (field: SortField) => {
    if (sortField === field) {
      setSortDirection((prev) => (prev === 'asc' ? 'desc' : 'asc'));
    } else {
      setSortField(field);
      setSortDirection(field === 'size' || field === 'packedSize' || field === 'modified' ? 'desc' : 'asc');
    }
  };

  const handleToggleRowCheck = (path: string) => {
    setSelectedPaths((prev) => {
      const next = new Set(prev);
      if (next.has(path)) next.delete(path);
      else next.add(path);
      return next;
    });
  };

  const handleToggleAllVisible = () => {
    setSelectedPaths((prev) => {
      const next = new Set(prev);
      if (allVisibleSelected) {
        visibleRows.forEach((row) => next.delete(row.path));
      } else {
        visibleRows.forEach((row) => next.add(row.path));
      }
      return next;
    });
  };

  const handleRowActivate = (row: BrowserRow) => {
    if (row.isDirectory) {
      setSearchQuery('');
      setCategoryFilter('all');
      setViewMode('folders');
      setCurrentFolder(row.path);
      return;
    }
    if (row.entry) {
      setActiveEntry(row.entry);
      if (window.innerWidth < 1024) {
        setMobilePreviewOpen(true);
      }
    }
  };

  const renderSortIcon = (field: SortField) => {
    if (sortField !== field) return null;
    return sortDirection === 'asc' ? (
      <ArrowUp className="h-3 w-3 shrink-0" aria-hidden="true" />
    ) : (
      <ArrowDown className="h-3 w-3 shrink-0" aria-hidden="true" />
    );
  };

  return (
    <main className="mx-auto max-w-[1440px] px-4 py-6 sm:px-6 lg:px-8">
      {/* Archive Summary Header */}
      <div className="flex flex-col justify-between gap-4 border-b border-[#E4E7EC] pb-5 md:flex-row md:items-center dark:border-[#222B38]">
        <div className="min-w-0">
          <h1 className="truncate text-xl font-semibold tracking-tight text-[#111827] sm:text-2xl dark:text-[#F3F4F6]">
            {archive.fileName}
          </h1>
          <p className="mt-1 flex flex-wrap items-center gap-x-2 gap-y-1 text-xs text-[#525B6B] tabular-nums sm:text-sm dark:text-[#9CA6B5]">
            <span className="font-medium text-[#111827] dark:text-[#F3F4F6]">{archive.format}</span>
            <span aria-hidden="true">·</span>
            <span>{formatBytes(archive.fileSize)}</span>
            <span aria-hidden="true">·</span>
            <span>
              {archive.fileCount} {archive.fileCount === 1 ? 'file' : 'files'}
            </span>
            {archive.folderCount > 0 && (
              <>
                <span aria-hidden="true">·</span>
                <span>
                  {archive.folderCount} {archive.folderCount === 1 ? 'folder' : 'folders'}
                </span>
              </>
            )}
            {savingsPct !== null && savingsPct > 0 && (
              <>
                <span aria-hidden="true">·</span>
                <span>{savingsPct}% space saved</span>
              </>
            )}
            {archive.isEncrypted && (
              <>
                <span aria-hidden="true">·</span>
                <span className="inline-flex items-center gap-1">
                  <Lock className="h-3 w-3" aria-hidden="true" />
                  Encrypted
                </span>
              </>
            )}
          </p>
        </div>

        <div className="flex items-center gap-2.5 shrink-0">
          <button
            type="button"
            onClick={onExtractAll}
            disabled={isBusy || archive.fileCount === 0}
            className="inline-flex min-h-[40px] items-center justify-center gap-2 rounded-md bg-[#1E3A5F] px-4 text-sm font-medium text-white transition-colors hover:bg-[#162C49] disabled:opacity-50 whitespace-nowrap shrink-0 dark:bg-[#254A78] dark:hover:bg-[#2D5990]"
          >
            <Download className="h-4 w-4" aria-hidden="true" />
            Extract All as ZIP
          </button>

          <button
            type="button"
            onClick={onCloseArchive}
            className="inline-flex min-h-[40px] items-center justify-center rounded-md border border-[#E4E7EC] bg-[#FFFFFF] px-3.5 text-sm font-medium text-[#111827] transition-colors hover:bg-[#F2F4F7] whitespace-nowrap shrink-0 dark:border-[#2A3546] dark:bg-[#131922] dark:text-[#F3F4F6] dark:hover:bg-[#1C2432]"
          >
            Close
          </button>
        </div>
      </div>

      {/* Workspace Container: Flat Single-Elevation Split Pane */}
      <div className="mt-6 overflow-hidden rounded-xl border border-[#E4E7EC] bg-[#FFFFFF] dark:border-[#222B38] dark:bg-[#131922]">
        <div className="grid grid-cols-1 lg:grid-cols-[minmax(0,1fr)_390px] xl:grid-cols-[minmax(0,1fr)_460px]">
          {/* Left Pane: Controls + File Table */}
          <div className="min-w-0 lg:border-r lg:border-[#E4E7EC] dark:lg:border-[#222B38]">
            {/* Toolbar: Breadcrumbs + Search + View Switch */}
            <div className="flex flex-col gap-3 border-b border-[#E4E7EC] px-4 py-3 sm:px-5 dark:border-[#222B38]">
              <div className="flex flex-wrap items-center justify-between gap-3">
                {/* Breadcrumbs */}
                <nav aria-label="Archive folder path" className="flex min-w-0 items-center gap-1 text-sm">
                  {currentFolder && viewMode === 'folders' && !isFiltering && (
                    <button
                      type="button"
                      onClick={() => setCurrentFolder(getParentPath(currentFolder))}
                      aria-label="Go to parent folder"
                      className="mr-1 inline-flex h-7 w-7 items-center justify-center rounded text-[#525B6B] hover:bg-[#F2F4F7] hover:text-[#111827] shrink-0 dark:text-[#9CA6B5] dark:hover:bg-[#1C2432] dark:hover:text-[#F3F4F6]"
                    >
                      <CornerLeftUp className="h-3.5 w-3.5" />
                    </button>
                  )}

                  {isFiltering || viewMode === 'flat' ? (
                    <span className="truncate font-medium text-[#111827] dark:text-[#F3F4F6]">
                      All files ({visibleRows.length})
                    </span>
                  ) : (
                    <ol className="flex min-w-0 flex-wrap items-center gap-1">
                      {breadcrumbs.map((crumb, index) => {
                        const isLast = index === breadcrumbs.length - 1;
                        return (
                          <li key={crumb.path || 'root'} className="flex min-w-0 items-center gap-1">
                            {index > 0 && (
                              <ChevronRight className="h-3.5 w-3.5 text-[#94A3B8] shrink-0" aria-hidden="true" />
                            )}
                            <button
                              type="button"
                              onClick={() => setCurrentFolder(crumb.path)}
                              disabled={isLast}
                              className={`max-w-[200px] truncate rounded px-1.5 py-0.5 text-sm transition-colors ${
                                isLast
                                  ? 'font-semibold text-[#111827] cursor-default dark:text-[#F3F4F6]'
                                  : 'font-medium text-[#525B6B] hover:bg-[#F2F4F7] hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:bg-[#1C2432] dark:hover:text-[#F3F4F6]'
                              }`}
                            >
                              {crumb.label}
                            </button>
                          </li>
                        );
                      })}
                    </ol>
                  )}
                </nav>

                {/* View Mode Toggle & Search */}
                <div className="flex w-full items-center gap-2 sm:w-auto">
                  <div className="relative flex-1 sm:w-56 sm:flex-none">
                    <Search
                      className="pointer-events-none absolute left-2.5 top-1/2 h-3.5 w-3.5 -translate-y-1/2 text-[#94A3B8]"
                      aria-hidden="true"
                    />
                    <input
                      ref={searchInputRef}
                      type="search"
                      value={searchQuery}
                      onChange={(e) => setSearchQuery(e.target.value)}
                      placeholder="Filter files..."
                      aria-label="Filter files inside archive"
                      className="h-8 w-full rounded-md border border-[#E4E7EC] bg-[#F8F9FB] pl-8 pr-7 text-xs text-[#111827] placeholder:text-[#64748B] focus:border-[#1E3A5F] focus:bg-[#FFFFFF] focus:outline-none dark:border-[#2A3546] dark:bg-[#0C1017] dark:text-[#F3F4F6] dark:focus:border-[#60A5FA]"
                    />
                    {searchQuery && (
                      <button
                        type="button"
                        onClick={() => setSearchQuery('')}
                        aria-label="Clear filter"
                        className="absolute right-1.5 top-1/2 -translate-y-1/2 rounded p-0.5 text-[#64748B] hover:text-[#111827] dark:hover:text-[#F3F4F6]"
                      >
                        <X className="h-3 w-3" />
                      </button>
                    )}
                  </div>

                  <div
                    role="group"
                    aria-label="View mode"
                    className="inline-flex rounded-md bg-[#F2F4F7] p-0.5 shrink-0 dark:bg-[#0C1017]"
                  >
                    <button
                      type="button"
                      onClick={() => setViewMode('folders')}
                      className={`rounded px-2.5 py-1 text-xs font-medium transition-colors whitespace-nowrap ${
                        viewMode === 'folders'
                          ? 'bg-[#FFFFFF] text-[#111827] shadow-sm dark:bg-[#1E2736] dark:text-[#F3F4F6]'
                          : 'text-[#525B6B] hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:text-[#F3F4F6]'
                      }`}
                    >
                      Folders
                    </button>
                    <button
                      type="button"
                      onClick={() => setViewMode('flat')}
                      className={`rounded px-2.5 py-1 text-xs font-medium transition-colors whitespace-nowrap ${
                        viewMode === 'flat'
                          ? 'bg-[#FFFFFF] text-[#111827] shadow-sm dark:bg-[#1E2736] dark:text-[#F3F4F6]'
                          : 'text-[#525B6B] hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:text-[#F3F4F6]'
                      }`}
                    >
                      Flat
                    </button>
                  </div>
                </div>
              </div>

              {/* Type Filter Row */}
              <div className="flex items-center gap-1 overflow-x-auto pb-0.5 pr-4" role="group" aria-label="Filter by file type">
                {FILTER_OPTIONS.map((opt) => {
                  const active = categoryFilter === opt.id;
                  return (
                    <button
                      key={opt.id}
                      type="button"
                      onClick={() => setCategoryFilter(opt.id)}
                      className={`rounded-md px-2.5 py-1 text-xs font-medium transition-colors whitespace-nowrap shrink-0 ${
                        active
                          ? 'bg-[#1E3A5F] text-white dark:bg-[#254A78]'
                          : 'text-[#525B6B] hover:bg-[#F2F4F7] hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:bg-[#1C2432] dark:hover:text-[#F3F4F6]'
                      }`}
                    >
                      {opt.label}
                    </button>
                  );
                })}
              </div>
            </div>

            {/* Contextual Selection Bar */}
            {selectedEntries.length > 0 && (
              <div className="flex flex-wrap items-center justify-between gap-3 border-b border-[#E4E7EC] bg-[#F2F5F9] px-4 py-2.5 text-xs sm:px-5 dark:border-[#222B38] dark:bg-[#182231]">
                <span className="font-medium text-[#111827] tabular-nums dark:text-[#F3F4F6]">
                  {selectedEntries.length} {selectedEntries.length === 1 ? 'file' : 'files'} selected{' '}
                  <span className="text-[#525B6B] dark:text-[#9CA6B5]">
                    · {formatBytes(selectedBytesTotal)}
                  </span>
                </span>
                <div className="flex items-center gap-2">
                  <button
                    type="button"
                    onClick={() => setSelectedPaths(new Set())}
                    className="rounded px-2.5 py-1 font-medium text-[#525B6B] hover:bg-[#E4E7EC]/60 hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:bg-[#222B38] dark:hover:text-[#F3F4F6]"
                  >
                    Clear
                  </button>
                  <button
                    type="button"
                    onClick={() => onExtractSelected(selectedEntries)}
                    disabled={isBusy}
                    className="inline-flex items-center gap-1.5 rounded-md bg-[#1E3A5F] px-3 py-1.5 font-medium text-white transition-colors hover:bg-[#162C49] disabled:opacity-50 whitespace-nowrap dark:bg-[#254A78] dark:hover:bg-[#2D5990]"
                  >
                    <Download className="h-3.5 w-3.5" aria-hidden="true" />
                    Extract Selected as ZIP
                  </button>
                </div>
              </div>
            )}

            {/* High-Density Sortable File Table */}
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-left text-sm">
                <thead>
                  <tr className="border-b border-[#E4E7EC] bg-[#F8F9FB] text-xs font-medium text-[#525B6B] dark:border-[#222B38] dark:bg-[#0C1017] dark:text-[#9CA6B5]">
                    <th className="w-10 py-2.5 pl-4 pr-2">
                      <input
                        type="checkbox"
                        checked={allVisibleSelected}
                        onChange={handleToggleAllVisible}
                        aria-label="Select all visible items"
                        className="h-3.5 w-3.5 rounded border-[#CBD5E1] accent-[#1E3A5F]"
                      />
                    </th>
                    <th className="py-2.5 pr-3">
                      <button
                        type="button"
                        onClick={() => handleToggleSort('name')}
                        className="inline-flex items-center gap-1 hover:text-[#111827] dark:hover:text-[#F3F4F6]"
                      >
                        Name {renderSortIcon('name')}
                      </button>
                    </th>
                    <th className="hidden w-24 py-2.5 pr-4 sm:table-cell">
                      <button
                        type="button"
                        onClick={() => handleToggleSort('type')}
                        className="inline-flex items-center gap-1 hover:text-[#111827] dark:hover:text-[#F3F4F6]"
                      >
                        Type {renderSortIcon('type')}
                      </button>
                    </th>
                    <th className="hidden w-24 py-2.5 pr-4 text-right sm:table-cell">
                      <button
                        type="button"
                        onClick={() => handleToggleSort('size')}
                        className="inline-flex items-center gap-1 hover:text-[#111827] dark:hover:text-[#F3F4F6]"
                      >
                        Size {renderSortIcon('size')}
                      </button>
                    </th>
                    <th className="hidden w-24 py-2.5 pr-4 text-right xl:table-cell">
                      <button
                        type="button"
                        onClick={() => handleToggleSort('packedSize')}
                        className="inline-flex items-center gap-1 hover:text-[#111827] dark:hover:text-[#F3F4F6]"
                      >
                        Packed {renderSortIcon('packedSize')}
                      </button>
                    </th>
                    <th className="hidden w-32 py-2.5 pr-4 text-right md:table-cell">
                      <button
                        type="button"
                        onClick={() => handleToggleSort('modified')}
                        className="inline-flex items-center gap-1 hover:text-[#111827] dark:hover:text-[#F3F4F6]"
                      >
                        Modified {renderSortIcon('modified')}
                      </button>
                    </th>
                    <th className="w-11 py-2.5 pr-3 text-right">
                      <span className="sr-only">Actions</span>
                    </th>
                  </tr>
                </thead>

                <tbody className="divide-y divide-[#E4E7EC] dark:divide-[#222B38]">
                  {visibleRows.length === 0 ? (
                    <tr>
                      <td colSpan={7} className="px-6 py-16 text-center">
                        <p className="text-sm font-medium text-[#111827] dark:text-[#F3F4F6]">
                          {isFiltering ? 'No matching files found' : 'This folder is empty'}
                        </p>
                        <p className="mt-1 text-xs text-[#525B6B] dark:text-[#9CA6B5]">
                          {isFiltering
                            ? 'Try a different search term or reset the file type filter.'
                            : 'Select another folder from the breadcrumb path above.'}
                        </p>
                        {isFiltering && (
                          <button
                            type="button"
                            onClick={() => {
                              setSearchQuery('');
                              setCategoryFilter('all');
                            }}
                            className="mt-4 inline-flex items-center rounded-md border border-[#E4E7EC] px-3 py-1.5 text-xs font-medium text-[#111827] hover:bg-[#F2F4F7] dark:border-[#2A3546] dark:text-[#F3F4F6] dark:hover:bg-[#1C2432]"
                          >
                            Reset Filters
                          </button>
                        )}
                      </td>
                    </tr>
                  ) : (
                    visibleRows.map((row) => {
                      const isActive = !row.isDirectory && activeEntry?.path === row.path;
                      const isChecked = selectedPaths.has(row.path);
                      return (
                        <tr
                          key={row.id}
                          className={`group transition-colors ${
                            isActive
                              ? 'bg-[#EEF3F9] dark:bg-[#1B2738]'
                              : 'hover:bg-[#F8F9FB] dark:hover:bg-[#18202C]'
                          }`}
                        >
                          <td className="py-2.5 pl-4 pr-2">
                            <input
                              type="checkbox"
                              checked={isChecked}
                              onChange={() => handleToggleRowCheck(row.path)}
                              aria-label={`Select ${row.name}`}
                              className="h-3.5 w-3.5 rounded border-[#CBD5E1] accent-[#1E3A5F]"
                            />
                          </td>

                          <td className="py-2 pr-3">
                            <button
                              type="button"
                              onClick={() => handleRowActivate(row)}
                              className="flex w-full min-w-0 items-center gap-2.5 py-0.5 text-left"
                            >
                              <FileIcon category={row.category} className="h-4 w-4 shrink-0" />
                              <span className="min-w-0 flex-1">
                                <span className="flex items-center gap-1.5 truncate font-medium text-[#111827] dark:text-[#F3F4F6]">
                                  <span className="truncate">{row.name}</span>
                                  {row.encrypted && (
                                    <Lock
                                      className="h-3 w-3 shrink-0 text-[#64748B]"
                                      aria-label="Encrypted"
                                    />
                                  )}
                                </span>
                                {(viewMode === 'flat' || isFiltering) && row.path !== row.name && (
                                  <span className="block truncate font-mono text-[11px] text-[#64748B] dark:text-[#8E99A9]">
                                    {row.path}
                                  </span>
                                )}
                                <span className="block text-[11px] text-[#64748B] tabular-nums dark:text-[#8E99A9]">
                                  {row.isDirectory && typeof row.itemCount === 'number'
                                    ? (
                                      <>
                                        {row.itemCount} {row.itemCount === 1 ? 'item' : 'items'}
                                        <span className="sm:hidden"> · {formatBytes(row.size)}</span>
                                      </>
                                    )
                                    : (
                                      <span className="sm:hidden">
                                        {getTypeLabel(row.name, false)} · {formatBytes(row.size)}
                                      </span>
                                    )}
                                </span>
                              </span>
                            </button>
                          </td>

                          <td className="hidden py-2.5 pr-4 text-xs text-[#525B6B] sm:table-cell dark:text-[#9CA6B5]">
                            {getTypeLabel(row.name, row.isDirectory)}
                          </td>

                          <td className="hidden py-2.5 pr-4 text-right font-mono text-xs text-[#111827] tabular-nums sm:table-cell dark:text-[#F3F4F6]">
                            {formatBytes(row.size)}
                          </td>

                          <td className="hidden py-2.5 pr-4 text-right font-mono text-xs text-[#525B6B] tabular-nums xl:table-cell dark:text-[#9CA6B5]">
                            {row.packedSize !== null ? formatBytes(row.packedSize) : '—'}
                          </td>

                          <td className="hidden py-2.5 pr-4 text-right text-xs text-[#525B6B] tabular-nums whitespace-nowrap md:table-cell dark:text-[#9CA6B5]">
                            {formatShortDate(row.modified)}
                          </td>

                          <td className="py-2 pr-3 text-right">
                            {row.entry && (
                              <button
                                type="button"
                                onClick={() => onDownloadEntry(row.entry!)}
                                aria-label={`Download ${row.name}`}
                                title={`Download ${row.name}`}
                                className="inline-flex h-8 w-8 items-center justify-center rounded text-[#525B6B] transition-colors hover:bg-[#E4E7EC]/70 hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:bg-[#2A3546] dark:hover:text-[#F3F4F6]"
                              >
                                <Download className="h-3.5 w-3.5" />
                              </button>
                            )}
                          </td>
                        </tr>
                      );
                    })
                  )}
                </tbody>
              </table>
            </div>
          </div>

          {/* Right Pane: Desktop Inspector & Live Preview */}
          <aside
            aria-label="File inspector and preview"
            className="hidden min-h-[520px] lg:flex lg:flex-col"
          >
            <FilePreviewPanel
              archive={archive}
              entry={activeEntry}
              onDownloadEntry={onDownloadEntry}
              onPasswordNeeded={onPasswordNeeded}
            />
          </aside>
        </div>
      </div>

      {/* Mobile Inspector Overlay Sheet */}
      {mobilePreviewOpen && activeEntry && (
        <div
          className="fixed inset-0 z-40 flex items-end bg-[#0F172A]/45 backdrop-blur-[2px] lg:hidden"
          role="dialog"
          aria-modal="true"
          aria-label={`Preview of ${activeEntry.name}`}
        >
          <div className="flex max-h-[88vh] w-full flex-col overflow-hidden rounded-t-2xl border-t border-[#E4E7EC] bg-[#FFFFFF] dark:border-[#222B38] dark:bg-[#131922]">
            <FilePreviewPanel
              archive={archive}
              entry={activeEntry}
              onDownloadEntry={onDownloadEntry}
              onCloseMobile={() => setMobilePreviewOpen(false)}
              onPasswordNeeded={onPasswordNeeded}
            />
          </div>
        </div>
      )}
    </main>
  );
}
