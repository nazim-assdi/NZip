import { ArrowUpRight, FileArchive, FolderOpen, ShieldCheck, Trash2, UploadCloud } from 'lucide-react';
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
    <main className="mx-auto max-w-[1180px] px-4 py-8 sm:px-6 sm:py-11 lg:px-8">
      <section className="relative isolate overflow-hidden rounded-[26px] border border-[#DCE5F1] bg-white shadow-[0_18px_60px_rgba(27,49,84,0.07)] dark:border-[#29394E] dark:bg-[#121D2B] dark:shadow-[0_24px_80px_rgba(0,0,0,0.18)]">
        <div aria-hidden="true" className="pointer-events-none absolute -right-28 -top-36 -z-10 h-[430px] w-[430px] rounded-full bg-[#315FE8]/[0.07] blur-3xl dark:bg-[#527BFF]/[0.12]" />
        <div className="grid items-center gap-9 px-6 py-9 sm:px-10 sm:py-11 lg:grid-cols-[1.05fr_0.95fr] lg:gap-12 lg:px-14 lg:py-14">
          <div>
            <div className="inline-flex items-center gap-2 rounded-full border border-[#DCE6F5] bg-[#F4F7FD] px-3 py-1.5 text-[10px] font-bold tracking-[0.15em] text-[#315FE8] dark:border-[#30466A] dark:bg-[#1A2A41] dark:text-[#9DB5FF]">
              <ShieldCheck className="h-3.5 w-3.5" />
              PRIVATE BY DESIGN
            </div>
            <h1 className="mt-5 max-w-[560px] text-[34px] font-bold leading-[1.12] tracking-[-0.045em] text-[#152238] sm:text-[42px] lg:text-[48px] dark:text-[#F1F5FB]">
              All your archives.
              <span className="block text-[#315FE8] dark:text-[#83A0FF]">One clean workspace.</span>
            </h1>
            <p className="mt-5 max-w-[510px] text-sm leading-7 text-[#68778D] sm:text-[15px] dark:text-[#A7B5C8]">
              Open, browse, preview and extract your files with a focused archive manager. Everything is processed locally in your browser.
            </p>
            <div className="mt-7 flex flex-wrap items-center gap-3">
              <button
                type="button"
                onClick={onBrowseFile}
                disabled={isLoading}
                className="inline-flex h-11 items-center justify-center gap-2 rounded-xl bg-[#315FE8] px-5 text-sm font-semibold text-white shadow-[0_7px_18px_rgba(49,95,232,0.2)] transition-all hover:-translate-y-0.5 hover:bg-[#244FCB] disabled:cursor-wait disabled:opacity-60"
              >
                <FolderOpen className="h-4 w-4" />
                {isLoading ? 'Opening archive…' : 'Open an archive'}
              </button>
              <button
                type="button"
                onClick={onSwitchToCreate}
                className="inline-flex h-11 items-center justify-center gap-2 rounded-xl border border-[#DFE6F0] bg-white px-5 text-sm font-semibold text-[#34445D] transition-colors hover:bg-[#F5F7FA] dark:border-[#34465E] dark:bg-[#182536] dark:text-[#D8E2F0] dark:hover:bg-[#203149]"
              >
                <FileArchive className="h-4 w-4" />
                Create ZIP
              </button>
            </div>
            <button
              type="button"
              onClick={onOpenSample}
              disabled={isLoading}
              className="mt-4 text-xs font-medium text-[#8491A4] underline decoration-[#C7D0DE] underline-offset-4 transition-colors hover:text-[#315FE8] dark:text-[#91A0B5] dark:decoration-[#53627A] dark:hover:text-[#AFC2FF]"
            >
              Explore a sample archive
            </button>
          </div>

          <div
            aria-label="Open an archive file"
            className="rounded-[22px] border border-dashed border-[#B9C9E0] bg-[#F7F9FC] p-5 sm:p-7 dark:border-[#405572] dark:bg-[#0F1926]"
          >
            <div className="flex min-h-[238px] flex-col items-center justify-center rounded-2xl border border-[#E5EBF3] bg-white/80 px-5 py-8 text-center dark:border-[#26384D] dark:bg-[#152234]/80">
              <div className="flex h-14 w-14 items-center justify-center rounded-2xl bg-[#EAF0FF] text-[#315FE8] dark:bg-[#24395D] dark:text-[#AFC2FF]">
                <UploadCloud className="h-7 w-7" strokeWidth={1.8} />
              </div>
              <h2 className="mt-5 text-base font-semibold text-[#1B2A42] dark:text-[#F0F4FB]">
                {isLoading ? 'Reading your archive' : 'Drop an archive to get started'}
              </h2>
              <p className="mt-2 max-w-[300px] text-xs leading-6 text-[#7B899D] dark:text-[#9AAAC0]">
                Drag a supported archive onto this window, or select one from your device.
              </p>
              <button
                type="button"
                onClick={onBrowseFile}
                disabled={isLoading}
                className="mt-5 inline-flex h-9 items-center justify-center rounded-lg border border-[#DCE4EF] bg-white px-4 text-xs font-semibold text-[#42536C] transition-colors hover:border-[#B8C9E4] hover:bg-[#F8FAFD] disabled:opacity-50 dark:border-[#34465E] dark:bg-[#1A2A3E] dark:text-[#D5DFEE] dark:hover:bg-[#22344C]"
              >
                Browse files
              </button>
            </div>
            <div className="mt-4 flex flex-wrap items-center justify-center gap-2">
              {['RAR', 'RAR5', 'ZIP', 'TAR', 'TAR.GZ', 'GZIP'].map((format) => (
                <span key={format} className="rounded-md border border-[#E0E7F0] bg-white px-2.5 py-1 text-[10px] font-bold tracking-[0.08em] text-[#8290A5] dark:border-[#2C3E54] dark:bg-[#172538] dark:text-[#A6B4C8]">
                  {format}
                </span>
              ))}
            </div>
          </div>
        </div>
      </section>

      {errorMessage && (
        <div role="alert" className="mt-5 flex items-start justify-between gap-4 rounded-xl border border-[#F4CACA] bg-[#FFF5F5] px-4 py-3 text-sm text-[#A52E36] dark:border-[#69363E] dark:bg-[#2B1A22] dark:text-[#FFB3BB]">
          <p className="leading-relaxed">{errorMessage}</p>
          <button type="button" onClick={onClearError} className="shrink-0 text-xs font-semibold underline underline-offset-2 hover:opacity-75">
            Dismiss
          </button>
        </div>
      )}

      <section className="mt-9 grid gap-4 sm:grid-cols-3">
        <div className="flex items-start gap-3 rounded-2xl border border-[#E5EAF1] bg-white px-4 py-4 dark:border-[#27384C] dark:bg-[#121D2B]">
          <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-[#EEF3FF] text-[#315FE8] dark:bg-[#243653] dark:text-[#AFC2FF]"><FileArchive className="h-4 w-4" /></span>
          <div><h3 className="text-xs font-semibold text-[#26364D] dark:text-[#E7EDF7]">Broad format support</h3><p className="mt-1 text-[11px] leading-5 text-[#8390A3] dark:text-[#99A9BE]">Browse RAR, ZIP, TAR and GZIP archives.</p></div>
        </div>
        <div className="flex items-start gap-3 rounded-2xl border border-[#E5EAF1] bg-white px-4 py-4 dark:border-[#27384C] dark:bg-[#121D2B]">
          <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-[#EEF3FF] text-[#315FE8] dark:bg-[#243653] dark:text-[#AFC2FF]"><ShieldCheck className="h-4 w-4" /></span>
          <div><h3 className="text-xs font-semibold text-[#26364D] dark:text-[#E7EDF7]">Offline-ready workspace</h3><p className="mt-1 text-[11px] leading-5 text-[#8390A3] dark:text-[#99A9BE]">After the first load, NZip caches its app and decoder for offline use.</p></div>
        </div>
        <div className="flex items-start gap-3 rounded-2xl border border-[#E5EAF1] bg-white px-4 py-4 dark:border-[#27384C] dark:bg-[#121D2B]">
          <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-[#EEF3FF] text-[#315FE8] dark:bg-[#243653] dark:text-[#AFC2FF]"><FolderOpen className="h-4 w-4" /></span>
          <div><h3 className="text-xs font-semibold text-[#26364D] dark:text-[#E7EDF7]">Inspect before extracting</h3><p className="mt-1 text-[11px] leading-5 text-[#8390A3] dark:text-[#99A9BE]">Search, filter and preview individual files.</p></div>
        </div>
      </section>

      {recentArchives.length > 0 && (
        <section aria-label="Recently opened archives" className="mt-10 overflow-hidden rounded-2xl border border-[#E5EAF1] bg-white dark:border-[#27384C] dark:bg-[#121D2B]">
          <div className="flex flex-wrap items-center justify-between gap-3 border-b border-[#E9EEF4] px-5 py-4 dark:border-[#293A50]">
            <div>
              <h2 className="text-sm font-semibold text-[#23334B] dark:text-[#E7EDF7]">Recent archives</h2>
              <p className="mt-1 text-[11px] text-[#8996A8] dark:text-[#91A1B7]">History stores file details only, not archive contents.</p>
            </div>
            <button type="button" onClick={onClearHistory} className="inline-flex items-center gap-1.5 rounded-lg px-2.5 py-1.5 text-xs font-semibold text-[#7B899D] transition-colors hover:bg-[#F3F6FA] hover:text-[#34445D] dark:text-[#9BAAC0] dark:hover:bg-[#1C2A3B] dark:hover:text-white">
              <Trash2 className="h-3.5 w-3.5" /> Clear history
            </button>
          </div>
          <ul className="divide-y divide-[#EDF1F6] dark:divide-[#26374B]">
            {recentArchives.map((item) => (
              <li key={item.id} className="flex flex-wrap items-center justify-between gap-3 px-5 py-3.5 text-sm transition-colors hover:bg-[#FAFBFD] dark:hover:bg-[#172536]">
                <div className="flex min-w-0 items-center gap-3">
                  <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-[#F0F4FA] text-[#627895] dark:bg-[#1D2D42] dark:text-[#A8B9D1]"><FileArchive className="h-4 w-4" /></span>
                  <div className="min-w-0">
                    <p className="truncate text-xs font-semibold text-[#2B3A51] dark:text-[#E3EAF4]">{item.fileName}</p>
                    <p className="mt-1 text-[10px] text-[#91A0B1] dark:text-[#8FA0B8]">{item.format} · {formatBytes(item.fileSize)} · {item.fileCount} files · {formatDateTime(item.openedAt)}</p>
                  </div>
                </div>
                <button type="button" onClick={onBrowseFile} aria-label={`Select file to reopen ${item.fileName}`} className="inline-flex items-center gap-1 rounded-lg px-2.5 py-1.5 text-xs font-semibold text-[#315FE8] transition-colors hover:bg-[#EEF3FF] dark:text-[#9DB5FF] dark:hover:bg-[#243653]">
                  Choose again <ArrowUpRight className="h-3 w-3" />
                </button>
              </li>
            ))}
          </ul>
        </section>
      )}
    </main>
  );
}
