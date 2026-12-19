import { useMemo, useRef, useState } from 'react';
import { Download, FolderPlus, Plus, Trash2 } from 'lucide-react';
import type { CompressionLevel, QueuedSourceFile } from '../types/archive';
import { createZipFromFiles, triggerDownloadBlob } from '../utils/archiveEngine';
import { calculateSavingsPercent, classifyFile, formatBytes } from '../utils/formatters';
import { FileIcon } from './FileIcon';

interface CreateArchiveViewProps {
  queuedFiles: QueuedSourceFile[];
  onAddFiles: (files: FileList | File[]) => void;
  onRemoveFile: (id: string) => void;
  onClearFiles: () => void;
  onInspectCreatedArchive: (fileName: string, buffer: ArrayBuffer) => void;
}

const COMPRESSION_OPTIONS: Array<{ id: CompressionLevel; label: string; detail: string }> = [
  { id: 'store', label: 'Store', detail: 'Fastest, no compression' },
  { id: 'balanced', label: 'Balanced', detail: 'Recommended size and speed' },
  { id: 'maximum', label: 'Maximum', detail: 'Smallest possible file' },
];

export function CreateArchiveView({
  queuedFiles,
  onAddFiles,
  onRemoveFile,
  onClearFiles,
  onInspectCreatedArchive,
}: CreateArchiveViewProps) {
  const [archiveName, setArchiveName] = useState('Archive');
  const [compression, setCompression] = useState<CompressionLevel>('balanced');
  const [isBuilding, setIsBuilding] = useState(false);
  const [progress, setProgress] = useState(0);
  const [statusLabel, setStatusLabel] = useState('');
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [lastBuilt, setLastBuilt] = useState<{
    fileName: string;
    originalSize: number;
    compressedSize: number;
    blob: Blob;
  } | null>(null);

  const fileInputRef = useRef<HTMLInputElement>(null);
  const folderInputRef = useRef<HTMLInputElement>(null);

  const totalRawSize = useMemo(
    () => queuedFiles.reduce((sum, item) => sum + item.file.size, 0),
    [queuedFiles]
  );

  const normalizedOutputName = useMemo(() => {
    const cleaned = archiveName.trim().replace(/[\\/:*?"<>|]/g, '_');
    const base = cleaned || 'Archive';
    return base.toLowerCase().endsWith('.zip') ? base : `${base}.zip`;
  }, [archiveName]);

  const handleBuild = async () => {
    if (queuedFiles.length === 0 || isBuilding) return;
    setErrorMessage(null);
    setIsBuilding(true);
    setProgress(5);
    setStatusLabel('Preparing files...');

    try {
      const blob = await createZipFromFiles(queuedFiles, compression, (pct, label) => {
        setProgress(pct);
        setStatusLabel(label);
      });
      triggerDownloadBlob(blob, normalizedOutputName);
      setLastBuilt({
        fileName: normalizedOutputName,
        originalSize: totalRawSize,
        compressedSize: blob.size,
        blob,
      });
    } catch (err) {
      setErrorMessage(err instanceof Error ? err.message : 'Unable to create archive.');
    } finally {
      setIsBuilding(false);
    }
  };

  const handleInspectBuilt = async () => {
    if (!lastBuilt) return;
    const buffer = await lastBuilt.blob.arrayBuffer();
    onInspectCreatedArchive(lastBuilt.fileName, buffer);
  };

  return (
    <main className="mx-auto max-w-[1040px] px-4 py-10 sm:px-6 lg:py-12">
      <div className="max-w-2xl">
        <h1 className="text-2xl font-semibold tracking-tight text-[#111827] sm:text-3xl dark:text-[#F3F4F6]">
          Create ZIP Archive
        </h1>
        <p className="mt-2 text-sm leading-relaxed text-[#525B6B] dark:text-[#9CA6B5]">
          Bundle individual files or entire folders into a standard, portable ZIP package directly inside your browser.
        </p>
      </div>

      {/* Hidden inputs for files and folders */}
      <input
        ref={fileInputRef}
        type="file"
        multiple
        tabIndex={-1}
        aria-hidden="true"
        className="sr-only"
        onChange={(e) => {
          if (e.target.files && e.target.files.length > 0) {
            onAddFiles(e.target.files);
            e.target.value = '';
          }
        }}
      />
      <input
        ref={folderInputRef}
        type="file"
        multiple
        tabIndex={-1}
        aria-hidden="true"
        webkitdirectory=""
        className="sr-only"
        onChange={(e) => {
          if (e.target.files && e.target.files.length > 0) {
            onAddFiles(e.target.files);
            e.target.value = '';
          }
        }}
      />

      {errorMessage && (
        <div
          role="alert"
          className="mt-6 rounded-lg border border-[#FECACA] bg-[#FEF2F2] px-4 py-3 text-sm text-[#991B1B] dark:border-[#7F1D1D] dark:bg-[#2A1215] dark:text-[#FCA5A5]"
        >
          {errorMessage}
        </div>
      )}

      {lastBuilt && (
        <div className="mt-6 flex flex-col justify-between gap-4 rounded-xl border border-[#BBF7D0] bg-[#F0FDF4] px-5 py-4 sm:flex-row sm:items-center dark:border-[#166534] dark:bg-[#0D2116]">
          <div className="text-sm">
            <p className="font-semibold text-[#166534] dark:text-[#86EFAC]">
              {lastBuilt.fileName} created and downloaded
            </p>
            <p className="mt-0.5 text-xs text-[#15803D] tabular-nums dark:text-[#4ADE80]">
              {formatBytes(lastBuilt.originalSize)} compressed to {formatBytes(lastBuilt.compressedSize)}
              {(() => {
                const pct = calculateSavingsPercent(lastBuilt.originalSize, lastBuilt.compressedSize);
                return pct !== null && pct > 0 ? ` (${pct}% smaller)` : '';
              })()}
            </p>
          </div>
          <button
            type="button"
            onClick={handleInspectBuilt}
            className="inline-flex h-9 items-center justify-center rounded-md border border-[#166534]/30 bg-white px-3.5 text-xs font-medium text-[#166534] transition-colors hover:bg-[#DCFCE7] whitespace-nowrap shrink-0 dark:border-[#4ADE80]/30 dark:bg-[#132C1D] dark:text-[#86EFAC]"
          >
            Inspect Archive
          </button>
        </div>
      )}

      <div className="mt-8 grid grid-cols-1 gap-6 lg:grid-cols-[minmax(0,1fr)_320px]">
        {/* Left Column: File Queue */}
        <section
          aria-label="Files to compress"
          className="overflow-hidden rounded-xl border border-[#E4E7EC] bg-[#FFFFFF] dark:border-[#222B38] dark:bg-[#131922]"
        >
          <div className="flex flex-wrap items-center justify-between gap-3 border-b border-[#E4E7EC] px-5 py-3.5 dark:border-[#222B38]">
            <h2 className="text-sm font-semibold text-[#111827] tabular-nums dark:text-[#F3F4F6]">
              Selected Files ({queuedFiles.length})
            </h2>
            <div className="flex items-center gap-2">
              <button
                type="button"
                onClick={() => fileInputRef.current?.click()}
                className="inline-flex h-8 items-center gap-1.5 rounded-md border border-[#E4E7EC] px-3 text-xs font-medium text-[#111827] transition-colors hover:bg-[#F2F4F7] whitespace-nowrap dark:border-[#2A3546] dark:text-[#F3F4F6] dark:hover:bg-[#1C2432]"
              >
                <Plus className="h-3.5 w-3.5" aria-hidden="true" />
                Add Files
              </button>
              <button
                type="button"
                onClick={() => folderInputRef.current?.click()}
                className="inline-flex h-8 items-center gap-1.5 rounded-md border border-[#E4E7EC] px-3 text-xs font-medium text-[#111827] transition-colors hover:bg-[#F2F4F7] whitespace-nowrap dark:border-[#2A3546] dark:text-[#F3F4F6] dark:hover:bg-[#1C2432]"
              >
                <FolderPlus className="h-3.5 w-3.5" aria-hidden="true" />
                Add Folder
              </button>
              {queuedFiles.length > 0 && (
                <button
                  type="button"
                  onClick={onClearFiles}
                  className="text-xs font-medium text-[#525B6B] hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:text-[#F3F4F6]"
                >
                  Clear
                </button>
              )}
            </div>
          </div>

          {queuedFiles.length === 0 ? (
            <div className="px-6 py-16 text-center">
              <p className="text-sm font-medium text-[#111827] dark:text-[#F3F4F6]">
                No files added yet
              </p>
              <p className="mt-1.5 text-xs text-[#525B6B] dark:text-[#9CA6B5]">
                Drop files anywhere on this page or click Add Files to build your archive.
              </p>
            </div>
          ) : (
            <ul className="max-h-[420px] divide-y divide-[#E4E7EC] overflow-auto dark:divide-[#222B38]">
              {queuedFiles.map((item) => (
                <li
                  key={item.id}
                  className="flex items-center justify-between gap-3 px-5 py-2.5 text-sm hover:bg-[#F8F9FB] dark:hover:bg-[#18202C]"
                >
                  <div className="flex min-w-0 items-center gap-2.5">
                    <FileIcon
                      category={classifyFile(item.file.name, false)}
                      className="h-4 w-4 shrink-0"
                    />
                    <span className="truncate text-[#111827] dark:text-[#F3F4F6]">
                      {item.relativePath}
                    </span>
                  </div>
                  <div className="flex items-center gap-3 shrink-0">
                    <span className="font-mono text-xs text-[#525B6B] tabular-nums dark:text-[#9CA6B5]">
                      {formatBytes(item.file.size)}
                    </span>
                    <button
                      type="button"
                      onClick={() => onRemoveFile(item.id)}
                      aria-label={`Remove ${item.relativePath}`}
                      className="rounded p-1 text-[#64748B] hover:bg-[#E4E7EC]/70 hover:text-[#111827] dark:hover:bg-[#2A3546] dark:hover:text-[#F3F4F6]"
                    >
                      <Trash2 className="h-3.5 w-3.5" />
                    </button>
                  </div>
                </li>
              ))}
            </ul>
          )}
        </section>

        {/* Right Column: Archive Settings */}
        <aside className="rounded-xl border border-[#E4E7EC] bg-[#FFFFFF] p-5 self-start dark:border-[#222B38] dark:bg-[#131922]">
          <h2 className="text-sm font-semibold text-[#111827] dark:text-[#F3F4F6]">
            Output Settings
          </h2>

          <div className="mt-4">
            <label
              htmlFor="output-archive-name"
              className="block text-xs font-medium text-[#111827] dark:text-[#F3F4F6]"
            >
              Archive Name
            </label>
            <input
              id="output-archive-name"
              type="text"
              value={archiveName}
              onChange={(e) => setArchiveName(e.target.value)}
              placeholder="Project_Files"
              className="mt-1.5 h-9 w-full rounded-md border border-[#CBD5E1] bg-[#FFFFFF] px-3 text-sm text-[#111827] focus:border-[#1E3A5F] focus:outline-none dark:border-[#334155] dark:bg-[#0C1017] dark:text-[#F3F4F6] dark:focus:border-[#60A5FA]"
            />
            <p className="mt-1 truncate font-mono text-[11px] text-[#525B6B] dark:text-[#9CA6B5]">
              Output: {normalizedOutputName}
            </p>
          </div>

          <fieldset className="mt-5">
            <legend className="text-xs font-medium text-[#111827] dark:text-[#F3F4F6]">
              Compression Level
            </legend>
            <div className="mt-2 space-y-1.5">
              {COMPRESSION_OPTIONS.map((opt) => {
                const selected = compression === opt.id;
                return (
                  <button
                    key={opt.id}
                    type="button"
                    onClick={() => setCompression(opt.id)}
                    className={`flex w-full items-center justify-between rounded-md border px-3 py-2 text-left transition-colors ${
                      selected
                        ? 'border-[#1E3A5F] bg-[#F2F5F9] text-[#111827] dark:border-[#60A5FA] dark:bg-[#182231] dark:text-[#F3F4F6]'
                        : 'border-[#E4E7EC] text-[#525B6B] hover:bg-[#F8F9FB] dark:border-[#222B38] dark:text-[#9CA6B5] dark:hover:bg-[#18202C]'
                    }`}
                  >
                    <span className="text-xs font-semibold">{opt.label}</span>
                    <span className="text-[11px]">{opt.detail}</span>
                  </button>
                );
              })}
            </div>
          </fieldset>

          <dl className="mt-5 divide-y divide-[#E4E7EC] border-y border-[#E4E7EC] text-xs dark:divide-[#222B38] dark:border-[#222B38]">
            <div className="flex items-center justify-between py-2">
              <dt className="text-[#525B6B] dark:text-[#9CA6B5]">Total Files</dt>
              <dd className="font-mono text-[#111827] tabular-nums dark:text-[#F3F4F6]">
                {queuedFiles.length}
              </dd>
            </div>
            <div className="flex items-center justify-between py-2">
              <dt className="text-[#525B6B] dark:text-[#9CA6B5]">Uncompressed Size</dt>
              <dd className="font-mono text-[#111827] tabular-nums dark:text-[#F3F4F6]">
                {formatBytes(totalRawSize)}
              </dd>
            </div>
          </dl>

          {isBuilding && (
            <div className="mt-4">
              <div className="flex items-center justify-between text-xs text-[#525B6B] dark:text-[#9CA6B5]">
                <span className="truncate">{statusLabel}</span>
                <span className="font-mono tabular-nums">{progress}%</span>
              </div>
              <div className="mt-1.5 h-1.5 w-full overflow-hidden rounded-full bg-[#E4E7EC] dark:bg-[#222B38]">
                <div
                  className="h-full rounded-full bg-[#1E3A5F] transition-[width] duration-150 dark:bg-[#60A5FA]"
                  style={{ width: `${progress}%` }}
                />
              </div>
            </div>
          )}

          <button
            type="button"
            onClick={handleBuild}
            disabled={queuedFiles.length === 0 || isBuilding}
            className="mt-5 inline-flex min-h-[42px] w-full items-center justify-center gap-2 rounded-md bg-[#1E3A5F] px-4 text-sm font-medium text-white transition-colors hover:bg-[#162C49] disabled:opacity-50 dark:bg-[#254A78] dark:hover:bg-[#2D5990]"
          >
            <Download className="h-4 w-4" aria-hidden="true" />
            {isBuilding ? 'Building ZIP...' : 'Build & Download ZIP'}
          </button>
        </aside>
      </div>
    </main>
  );
}
