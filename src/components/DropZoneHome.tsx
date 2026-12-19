import { ArrowUpRight, FolderOpen, Trash2 } from 'lucide-react';
import type { RecentArchiveRecord } from '../types/archive';
import { formatBytes, formatDateTime } from '../utils/formatters';

interface DropZoneHomeProps {
  onBrowseFile: () => void;
  onOpenSample: () => void;
  onSwitchToCreate: () => void;
  isLoading: boolean;
  errorMessage: string | null;
  onClearError: () => void;
  recentArchives: RecentArchiveRecord[];
  onClearHistory: () => void;
}

export function DropZoneHome({
  onBrowseFile,
  onOpenSample,
  onSwitchToCreate,
  isLoading,
  errorMessage,
  onClearError,
  recentArchives,
  onClearHistory,
}: DropZoneHomeProps) {
  return (
    <main className="mx-auto max-w-[1040px] px-4 py-8 sm:px-6 sm:py-10 lg:py-11">
      {/* Intro Heading */}
      <div className="mx-auto max-w-2xl text-center">
        <h1
          className="text-3xl font-semibold tracking-tight text-[#111827] sm:text-4xl lg:text-[2.6rem] lg:leading-[1.15] dark:text-[#F3F4F6]"
          style={{ textWrap: 'balance' }}
        >
          Open and extract archives without clutter.
        </h1>
        <p className="mt-3 text-[15px] leading-relaxed text-[#525B6B] sm:text-base dark:text-[#9CA6B5]">
          Inspect RAR, ZIP, TAR, and GZIP packages directly in your browser. Preview documents before extracting, verify file integrity, and keep everything private on your device.
        </p>
      </div>

      {/* Primary Error Banner (if invalid/corrupt file dropped) */}
      {errorMessage && (
        <div
          role="alert"
          className="mx-auto mt-6 flex max-w-2xl items-start justify-between gap-4 rounded-lg border border-[#FECACA] bg-[#FEF2F2] px-4 py-3 text-sm text-[#991B1B] dark:border-[#7F1D1D] dark:bg-[#2A1215] dark:text-[#FCA5A5]"
        >
          <p className="leading-relaxed">{errorMessage}</p>
          <button
            type="button"
            onClick={onClearError}
            className="text-xs font-medium underline underline-offset-2 whitespace-nowrap shrink-0 hover:opacity-80"
          >
            Dismiss
          </button>
        </div>
      )}

      {/* Dominant Drop Surface */}
      <section
        aria-label="Open an archive file"
        className="mx-auto mt-7 max-w-2xl rounded-xl border border-dashed border-[#CBD5E1] bg-[#FFFFFF] px-6 py-9 text-center transition-colors sm:px-12 sm:py-11 dark:border-[#2E3A4B] dark:bg-[#131922]"
      >
        <div className="mx-auto flex h-12 w-12 items-center justify-center rounded-lg border border-[#E4E7EC] bg-[#F8F9FB] text-[#1E3A5F] dark:border-[#222B38] dark:bg-[#0C1017] dark:text-[#60A5FA]">
          <FolderOpen className="h-5 w-5" aria-hidden="true" />
        </div>

        <h2 className="mt-4 text-lg font-semibold text-[#111827] dark:text-[#F3F4F6]">
          {isLoading ? 'Reading archive contents...' : 'Drop an archive here to open it'}
        </h2>

        <p className="mt-1.5 text-sm text-[#525B6B] dark:text-[#9CA6B5]">
          RAR4 <span aria-hidden="true">·</span> RAR5 <span aria-hidden="true">·</span> ZIP{' '}
          <span aria-hidden="true">·</span> TAR <span aria-hidden="true">·</span> TAR.GZ{' '}
          <span aria-hidden="true">·</span> GZIP
        </p>

        <div className="mt-6 flex flex-col items-center justify-center gap-3 sm:flex-row">
          <button
            type="button"
            onClick={onBrowseFile}
            disabled={isLoading}
            className="inline-flex min-h-[44px] w-full items-center justify-center rounded-md bg-[#1E3A5F] px-6 text-sm font-medium text-white transition-colors hover:bg-[#162C49] disabled:opacity-60 whitespace-nowrap sm:w-auto dark:bg-[#254A78] dark:hover:bg-[#2D5990]"
          >
            {isLoading ? 'Opening...' : 'Select Archive File'}
          </button>

          <button
            type="button"
            onClick={onOpenSample}
            disabled={isLoading}
            className="inline-flex min-h-[44px] w-full items-center justify-center rounded-md border border-[#E4E7EC] bg-[#FFFFFF] px-5 text-sm font-medium text-[#111827] transition-colors hover:bg-[#F2F4F7] disabled:opacity-60 whitespace-nowrap sm:w-auto dark:border-[#2A3546] dark:bg-[#131922] dark:text-[#F3F4F6] dark:hover:bg-[#1C2432]"
          >
            Open Sample Archive
          </button>
        </div>

        <p className="mt-4 text-xs text-[#525B6B] dark:text-[#9CA6B5]">
          Need to bundle files instead?{' '}
          <button
            type="button"
            onClick={onSwitchToCreate}
            className="font-medium text-[#1E3A5F] underline underline-offset-2 hover:opacity-80 dark:text-[#60A5FA]"
          >
            Create a ZIP archive
          </button>
        </p>
      </section>

      {/* Quiet Editorial Capability Strip */}
      <div className="mx-auto mt-10 grid max-w-3xl grid-cols-1 gap-6 border-t border-[#E4E7EC] pt-8 sm:grid-cols-3 sm:gap-8 dark:border-[#222B38]">
        <div>
          <h3 className="text-sm font-semibold text-[#111827] dark:text-[#F3F4F6]">
            Preview Before Extracting
          </h3>
          <p className="mt-1.5 text-sm leading-relaxed text-[#525B6B] dark:text-[#9CA6B5]">
            Read documents, CSV tables, code, images, and PDFs directly inside the inspector pane.
          </p>
        </div>
        <div>
          <h3 className="text-sm font-semibold text-[#111827] dark:text-[#F3F4F6]">
            Password & Integrity Support
          </h3>
          <p className="mt-1.5 text-sm leading-relaxed text-[#525B6B] dark:text-[#9CA6B5]">
            Open encrypted RAR archives, inspect CRC32 headers, and compute SHA-256 digests on demand.
          </p>
        </div>
        <div>
          <h3 className="text-sm font-semibold text-[#111827] dark:text-[#F3F4F6]">
            Strictly Local Processing
          </h3>
          <p className="mt-1.5 text-sm leading-relaxed text-[#525B6B] dark:text-[#9CA6B5]">
            Decoding and extraction run entirely inside your browser memory with no file uploads or pop-ups.
          </p>
        </div>
      </div>

      {/* Recent Archives Metadata Log (only shown when populated) */}
      {recentArchives.length > 0 && (
        <section aria-label="Recently opened archives" className="mx-auto mt-12 max-w-3xl border-t border-[#E4E7EC] pt-8 dark:border-[#222B38]">
          <div className="flex items-center justify-between gap-4">
            <h2 className="text-sm font-semibold text-[#111827] dark:text-[#F3F4F6]">
              Recent Activity
            </h2>
            <button
              type="button"
              onClick={onClearHistory}
              className="inline-flex items-center gap-1.5 text-xs font-medium text-[#525B6B] transition-colors hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:text-[#F3F4F6]"
            >
              <Trash2 className="h-3.5 w-3.5" aria-hidden="true" />
              Clear history
            </button>
          </div>
          <p className="mt-1 text-xs text-[#525B6B] dark:text-[#9CA6B5]">
            Metadata only — browsers do not persist local file contents after closing.
          </p>

          <ul className="mt-4 divide-y divide-[#E4E7EC] border-y border-[#E4E7EC] bg-[#FFFFFF] dark:divide-[#222B38] dark:border-[#222B38] dark:bg-[#131922]">
            {recentArchives.map((item) => (
              <li key={item.id} className="flex flex-wrap items-center justify-between gap-3 px-4 py-3 text-sm">
                <span className="truncate font-medium text-[#111827] dark:text-[#F3F4F6]">
                  {item.fileName}
                </span>
                <div className="flex items-center gap-2 text-xs text-[#525B6B] tabular-nums dark:text-[#9CA6B5]">
                  <span>{item.format}</span>
                  <span aria-hidden="true">·</span>
                  <span>{formatBytes(item.fileSize)}</span>
                  <span aria-hidden="true">·</span>
                  <span>{item.fileCount} {item.fileCount === 1 ? 'file' : 'files'}</span>
                  <span aria-hidden="true">·</span>
                  <span>{formatDateTime(item.openedAt)}</span>
                  <button
                    type="button"
                    onClick={onBrowseFile}
                    aria-label={`Select file to reopen ${item.fileName}`}
                    className="ml-1 inline-flex items-center gap-0.5 font-medium text-[#1E3A5F] hover:underline dark:text-[#60A5FA]"
                  >
                    Open
                    <ArrowUpRight className="h-3 w-3" aria-hidden="true" />
                  </button>
                </div>
              </li>
            ))}
          </ul>
        </section>
      )}
    </main>
  );
}
