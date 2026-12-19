import { useCallback, useEffect, useRef, useState } from 'react';
import { FolderOpen } from 'lucide-react';
import {
  PasswordRequiredError,
  type AppSection,
  type ArchiveEntry,
  type OpenedArchive,
  type QueuedSourceFile,
  type RecentArchiveRecord,
} from './types/archive';
import {
  exportEntriesAsZip,
  extractEntriesToFolder,
  getSuggestedZipName,
  openArchiveFile,
  triggerDownloadBlob,
  triggerDownloadBytes,
  supportsFolderExtraction,
} from './utils/archiveEngine';
import { buildSampleArchive } from './utils/sampleArchive';
import {
  clearRecentArchives,
  loadRecentArchives,
  loadSavedTheme,
  saveRecentArchive,
  saveTheme,
} from './utils/recentHistory';
import { TopBar } from './components/TopBar';
import { DropZoneHome } from './components/DropZoneHome';
import { ArchiveBrowser } from './components/ArchiveBrowser';
import { CreateArchiveView } from './components/CreateArchiveView';
import { PasswordModal } from './components/PasswordModal';

interface PendingPasswordRequest {
  fileName: string;
  buffer: ArrayBuffer;
  errorMessage: string | null;
}

interface NoticeState {
  tone: 'info' | 'success' | 'error';
  message: string;
  progress?: number;
}

export default function App() {
  const [theme, setTheme] = useState<'light' | 'dark'>(() => loadSavedTheme());
  const [activeSection, setActiveSection] = useState<AppSection>('open');
  const [archive, setArchive] = useState<OpenedArchive | null>(null);
  const [isOpening, setIsOpening] = useState(false);
  const [openError, setOpenError] = useState<string | null>(null);
  const [passwordRequest, setPasswordRequest] = useState<PendingPasswordRequest | null>(null);
  const [isPasswordSubmitting, setIsPasswordSubmitting] = useState(false);
  const [recentArchives, setRecentArchives] = useState<RecentArchiveRecord[]>(() =>
    loadRecentArchives()
  );
  const [queuedFiles, setQueuedFiles] = useState<QueuedSourceFile[]>([]);
  const [isDraggingOver, setIsDraggingOver] = useState(false);
  const [isBusy, setIsBusy] = useState(false);
  const [notice, setNotice] = useState<NoticeState | null>(null);

  const rawBufferRef = useRef<ArrayBuffer | null>(null);
  const rawFileNameRef = useRef<string | null>(null);
  const fileInputRef = useRef<HTMLInputElement>(null);
  const dragCounterRef = useRef(0);
  const noticeTimerRef = useRef<number | null>(null);

  // Sync Tailwind v4 class-based dark mode with <html>.
  useEffect(() => {
    const root = document.documentElement;
    if (theme === 'dark') {
      root.classList.add('dark');
    } else {
      root.classList.remove('dark');
    }
    saveTheme(theme);
  }, [theme]);

  const showTransientNotice = useCallback((next: NoticeState, autoDismissMs = 3800) => {
    if (noticeTimerRef.current !== null) {
      window.clearTimeout(noticeTimerRef.current);
      noticeTimerRef.current = null;
    }
    setNotice(next);
    if (autoDismissMs > 0) {
      noticeTimerRef.current = window.setTimeout(() => {
        setNotice(null);
        noticeTimerRef.current = null;
      }, autoDismissMs);
    }
  }, []);

  const loadArchiveBuffer = useCallback(
    async (fileName: string, buffer: ArrayBuffer, password?: string, recordHistory = true) => {
      setOpenError(null);
      if (password) {
        setIsPasswordSubmitting(true);
      } else {
        setIsOpening(true);
      }

      try {
        const opened = await openArchiveFile(fileName, buffer, password);
        rawBufferRef.current = buffer;
        rawFileNameRef.current = fileName;
        setArchive(opened);
        setPasswordRequest(null);
        setActiveSection('open');
        if (recordHistory) {
          setRecentArchives(saveRecentArchive(opened));
        }
      } catch (err) {
        if (err instanceof PasswordRequiredError) {
          rawBufferRef.current = buffer;
          rawFileNameRef.current = fileName;
          setPasswordRequest({
            fileName,
            buffer,
            errorMessage: err.isWrongPassword ? err.message : null,
          });
        } else {
          setOpenError(
            err instanceof Error
              ? err.message
              : 'Could not open this file. Please ensure it is a valid RAR, ZIP, TAR, TAR.GZ, or GZIP archive.'
          );
        }
      } finally {
        setIsOpening(false);
        setIsPasswordSubmitting(false);
      }
    },
    []
  );

  const handleSelectedOpenFile = useCallback(
    async (file: File) => {
      try {
        const buffer = await file.arrayBuffer();
        await loadArchiveBuffer(file.name, buffer);
      } catch {
        setOpenError(`Unable to read "${file.name}". Please try selecting the file again.`);
      }
    },
    [loadArchiveBuffer]
  );

  const handleOpenSample = useCallback(async () => {
    setOpenError(null);
    setIsOpening(true);
    try {
      const sample = await buildSampleArchive();
      await loadArchiveBuffer(sample.fileName, sample.buffer, undefined, false);
    } catch (err) {
      setOpenError(err instanceof Error ? err.message : 'Unable to load sample archive.');
      setIsOpening(false);
    }
  }, [loadArchiveBuffer]);

  const handleAddQueuedFiles = useCallback((files: FileList | File[]) => {
    const incoming = Array.from(files);
    if (incoming.length === 0) return;

    setQueuedFiles((prev) => {
      const existingKeys = new Set(prev.map((p) => `${p.relativePath}:${p.file.size}`));
      const additions: QueuedSourceFile[] = [];
      for (const file of incoming) {
        const rel =
          (file as File & { webkitRelativePath?: string }).webkitRelativePath || file.name;
        const key = `${rel}:${file.size}`;
        if (!existingKeys.has(key)) {
          additions.push({
            id: `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 8)}`,
            file,
            relativePath: rel,
          });
        }
      }
      return [...prev, ...additions];
    });
  }, []);

  // Global keyboard shortcut: Cmd/Ctrl+O opens the file picker.
  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'o') {
        event.preventDefault();
        fileInputRef.current?.click();
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, []);

  // Full-window drag-and-drop support.
  useEffect(() => {
    const hasFiles = (event: DragEvent) =>
      Boolean(event.dataTransfer && Array.from(event.dataTransfer.types).includes('Files'));

    const onDragEnter = (event: DragEvent) => {
      if (!hasFiles(event)) return;
      event.preventDefault();
      dragCounterRef.current += 1;
      setIsDraggingOver(true);
    };

    const onDragOver = (event: DragEvent) => {
      if (!hasFiles(event)) return;
      event.preventDefault();
    };

    const onDragLeave = (event: DragEvent) => {
      if (!hasFiles(event)) return;
      dragCounterRef.current = Math.max(0, dragCounterRef.current - 1);
      if (dragCounterRef.current === 0) {
        setIsDraggingOver(false);
      }
    };

    const onDrop = (event: DragEvent) => {
      if (!hasFiles(event)) return;
      event.preventDefault();
      dragCounterRef.current = 0;
      setIsDraggingOver(false);
      const dropped = event.dataTransfer?.files;
      if (!dropped || dropped.length === 0) return;

      if (activeSection === 'create') {
        handleAddQueuedFiles(dropped);
      } else {
        handleSelectedOpenFile(dropped[0]);
      }
    };

    window.addEventListener('dragenter', onDragEnter);
    window.addEventListener('dragover', onDragOver);
    window.addEventListener('dragleave', onDragLeave);
    window.addEventListener('drop', onDrop);
    return () => {
      window.removeEventListener('dragenter', onDragEnter);
      window.removeEventListener('dragover', onDragOver);
      window.removeEventListener('dragleave', onDragLeave);
      window.removeEventListener('drop', onDrop);
    };
  }, [activeSection, handleAddQueuedFiles, handleSelectedOpenFile]);

  const handleRequestPassword = useCallback(() => {
    if (rawBufferRef.current && rawFileNameRef.current) {
      setPasswordRequest({
        fileName: rawFileNameRef.current,
        buffer: rawBufferRef.current,
        errorMessage: null,
      });
    }
  }, []);

  const handleDownloadEntry = useCallback(
    async (entry: ArchiveEntry) => {
      if (!archive) return;
      try {
        const bytes = await archive.getEntryBytes(entry);
        triggerDownloadBytes(bytes, entry.name);
        showTransientNotice({ tone: 'success', message: `Downloaded ${entry.name}` }, 2600);
      } catch (err) {
        if (err instanceof PasswordRequiredError) {
          handleRequestPassword();
        } else {
          showTransientNotice({
            tone: 'error',
            message: err instanceof Error ? err.message : `Could not extract ${entry.name}.`,
          });
        }
      }
    },
    [archive, handleRequestPassword, showTransientNotice]
  );

  const handleExtractBundle = useCallback(
    async (entries: ArchiveEntry[], suffix?: string) => {
      if (!archive || entries.length === 0) return;
      setIsBusy(true);

      try {
        const fileCount = entries.filter((entry) => !entry.isDirectory).length;
        if (fileCount === 0) {
          throw new Error('No files selected to extract.');
        }

        if (supportsFolderExtraction()) {
          showTransientNotice({ tone: 'info', message: 'Choose a destination folder…', progress: 0 }, 0);
          await extractEntriesToFolder(archive, entries, (percent, label) => {
            setNotice({ tone: 'info', message: label, progress: percent });
          });
          showTransientNotice(
            { tone: 'success', message: `Extracted ${fileCount} ${fileCount === 1 ? 'file' : 'files'} to the selected folder.` },
            4200
          );
        } else {
          showTransientNotice({ tone: 'info', message: 'Preparing ZIP fallback…', progress: 5 }, 0);
          const blob = await exportEntriesAsZip(archive, entries, (percent, label) => {
            setNotice({ tone: 'info', message: label, progress: percent });
          });
          const outName = getSuggestedZipName(archive.fileName, suffix);
          triggerDownloadBlob(blob, outName);
          showTransientNotice(
            { tone: 'info', message: `Folder access is unavailable in this browser. Downloaded ${outName} instead.` },
            5200
          );
        }
      } catch (err) {
        if (err instanceof PasswordRequiredError) {
          setNotice(null);
          handleRequestPassword();
        } else if (err instanceof DOMException && err.name === 'AbortError') {
          showTransientNotice({ tone: 'info', message: 'Extraction cancelled.' });
        } else {
          showTransientNotice({
            tone: 'error',
            message: err instanceof Error ? err.message : 'Extraction failed.',
          });
        }
      } finally {
        setIsBusy(false);
      }
    },
    [archive, handleRequestPassword, showTransientNotice]
  );

  const handleClearHistory = () => {
    clearRecentArchives();
    setRecentArchives([]);
  };

  const handleCloseArchive = () => {
    setArchive(null);
    rawBufferRef.current = null;
    rawFileNameRef.current = null;
    setOpenError(null);
  };

  const handleTopBarPrimaryAction = () => {
    if (activeSection === 'create') {
      const addInput = document.querySelector<HTMLInputElement>('main input[type="file"]');
      addInput?.click();
      return;
    }
    fileInputRef.current?.click();
  };

  return (
    <div className="flex min-h-screen flex-col bg-[#F8F9FB] text-[#111827] dark:bg-[#0C1017] dark:text-[#F3F4F6]">
      <input
        ref={fileInputRef}
        type="file"
        tabIndex={-1}
        aria-hidden="true"
        accept=".rar,.zip,.tar,.gz,.tgz,.tar.gz,.cbz,.jar,.epub"
        className="sr-only"
        onChange={(e) => {
          const picked = e.target.files?.[0];
          if (picked) {
            handleSelectedOpenFile(picked);
            e.target.value = '';
          }
        }}
      />

      <TopBar
        activeSection={activeSection}
        onSelectSection={setActiveSection}
        onPrimaryAction={handleTopBarPrimaryAction}
        primaryActionLabel={activeSection === 'create' ? 'Add files' : 'Open archive'}
        theme={theme}
        onToggleTheme={() => setTheme((prev) => (prev === 'light' ? 'dark' : 'light'))}
        hasOpenArchive={Boolean(archive)}
      />

      {/* Active Extraction / Download Notice */}
      {notice && (
        <div
          role="status"
          aria-live="polite"
          className="border-b border-[#E4E7EC] bg-[#FFFFFF] dark:border-[#222B38] dark:bg-[#131922]"
        >
          <div className="mx-auto flex max-w-[1440px] flex-col gap-1.5 px-4 py-2.5 sm:px-6 lg:px-8">
            <div className="flex items-center justify-between gap-4 text-xs">
              <span
                className={
                  notice.tone === 'error'
                    ? 'font-medium text-[#B91C1C] dark:text-[#FCA5A5]'
                    : notice.tone === 'success'
                    ? 'font-medium text-[#166534] dark:text-[#86EFAC]'
                    : 'font-medium text-[#111827] dark:text-[#F3F4F6]'
                }
              >
                {notice.message}
              </span>
              {typeof notice.progress === 'number' && (
                <span className="font-mono text-[#525B6B] tabular-nums dark:text-[#9CA6B5]">
                  {notice.progress}%
                </span>
              )}
            </div>
            {typeof notice.progress === 'number' && (
              <div className="h-1 w-full overflow-hidden rounded-full bg-[#E4E7EC] dark:bg-[#222B38]">
                <div
                  className="h-full rounded-full bg-[#315FE8] transition-[width] duration-150 dark:bg-[#83A0FF]"
                  style={{ width: `${notice.progress}%` }}
                />
              </div>
            )}
          </div>
        </div>
      )}

      {/* Main Content */}
      <div className="flex-1">
        {activeSection === 'create' ? (
          <CreateArchiveView
            queuedFiles={queuedFiles}
            onAddFiles={handleAddQueuedFiles}
            onRemoveFile={(id) => setQueuedFiles((prev) => prev.filter((item) => item.id !== id))}
            onClearFiles={() => setQueuedFiles([])}
            onInspectCreatedArchive={(fileName, buffer) => {
              loadArchiveBuffer(fileName, buffer);
            }}
          />
        ) : archive ? (
          <ArchiveBrowser
            archive={archive}
            onExtractAll={() => handleExtractBundle(archive.entries)}
            onExtractSelected={(entries) => handleExtractBundle(entries, 'selected')}
            onDownloadEntry={handleDownloadEntry}
            onCloseArchive={handleCloseArchive}
            onPasswordNeeded={handleRequestPassword}
            isBusy={isBusy}
          />
        ) : (
          <DropZoneHome
            onBrowseFile={() => fileInputRef.current?.click()}
            onOpenSample={handleOpenSample}
            onSwitchToCreate={() => setActiveSection('create')}
            isLoading={isOpening}
            errorMessage={openError}
            onClearError={() => setOpenError(null)}
            recentArchives={recentArchives}
            onClearHistory={handleClearHistory}
          />
        )}
      </div>

      {/* Subtle Footer */}
      <footer className="mt-8 border-t border-[#E4E7EC] dark:border-[#222B38]">
        <div className="mx-auto flex max-w-[1440px] flex-col items-center justify-between gap-2 px-4 py-5 text-xs text-[#525B6B] sm:flex-row sm:px-6 lg:px-8 dark:text-[#9CA6B5]">
          <span className="font-semibold tracking-[0.12em]">NZIP · N TECH</span>
          <span>Local archive processing. Your files stay on your device.</span>
        </div>
      </footer>

      {/* Password Modal for Encrypted RARs */}
      {passwordRequest && (
        <PasswordModal
          fileName={passwordRequest.fileName}
          errorMessage={passwordRequest.errorMessage}
          isSubmitting={isPasswordSubmitting}
          onSubmit={(password) => {
            loadArchiveBuffer(passwordRequest.fileName, passwordRequest.buffer, password);
          }}
          onCancel={() => {
            setPasswordRequest(null);
            setIsPasswordSubmitting(false);
          }}
        />
      )}

      {/* Full-Viewport Drag Overlay */}
      {isDraggingOver && (
        <div
          aria-hidden="true"
          className="pointer-events-none fixed inset-0 z-50 flex items-center justify-center bg-[#315FE8]/10 p-6 backdrop-blur-[2px]"
        >
          <div className="flex flex-col items-center rounded-xl border-2 border-dashed border-[#315FE8] bg-[#FFFFFF] px-10 py-8 text-center shadow-lg dark:border-[#83A0FF] dark:bg-[#131922]">
            <FolderOpen className="h-8 w-8 text-[#315FE8] dark:text-[#83A0FF]" />
            <p className="mt-3 text-base font-semibold text-[#111827] dark:text-[#F3F4F6]">
              {activeSection === 'create'
                ? 'Drop files to add to your archive'
                : 'Release to open archive'}
            </p>
            <p className="mt-1 text-xs text-[#525B6B] dark:text-[#9CA6B5]">
              {activeSection === 'create'
                ? 'Files are queued privately in your browser'
                : 'Supports RAR, ZIP, TAR, TAR.GZ, and GZIP'}
            </p>
          </div>
        </div>
      )}
    </div>
  );
}
