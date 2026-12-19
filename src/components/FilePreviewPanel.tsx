import { useEffect, useMemo, useState } from 'react';
import { Check, Copy, Download, ShieldCheck, X } from 'lucide-react';
import { PasswordRequiredError, type ArchiveEntry, type OpenedArchive } from '../types/archive';
import { getExtension } from '../utils/archivePaths';
import {
  calculateSavingsPercent,
  computeSha256Hex,
  formatBytes,
  formatShortDate,
  getMimeType,
  getTypeLabel,
  isAudioFile,
  isCsvFile,
  isImageFile,
  isPdfFile,
  isTextFile,
  isVideoFile,
  looksLikeText,
  parseDelimitedText,
} from '../utils/formatters';
import { FileIcon } from './FileIcon';

const MAX_TEXT_PREVIEW_BYTES = 200 * 1024;
const MAX_MEDIA_PREVIEW_BYTES = 35 * 1024 * 1024;

interface FilePreviewPanelProps {
  archive: OpenedArchive;
  entry: ArchiveEntry | null;
  onDownloadEntry: (entry: ArchiveEntry) => void;
  onCloseMobile?: () => void;
  onPasswordNeeded: () => void;
}

type PreviewKind =
  | 'loading'
  | 'image'
  | 'audio'
  | 'video'
  | 'pdf'
  | 'csv'
  | 'text'
  | 'binary'
  | 'error';

export function FilePreviewPanel({
  archive,
  entry,
  onDownloadEntry,
  onCloseMobile,
  onPasswordNeeded,
}: FilePreviewPanelProps) {
  const [kind, setKind] = useState<PreviewKind>('loading');
  const [textContent, setTextContent] = useState('');
  const [isTruncated, setIsTruncated] = useState(false);
  const [blobUrl, setBlobUrl] = useState<string | null>(null);
  const [errorText, setErrorText] = useState<string | null>(null);
  const [rawBytes, setRawBytes] = useState<Uint8Array | null>(null);
  const [csvMode, setCsvMode] = useState<'table' | 'raw'>('table');
  const [sha256, setSha256] = useState<string | null>(null);
  const [computingHash, setComputingHash] = useState(false);
  const [copiedKey, setCopiedKey] = useState<'text' | 'hash' | null>(null);

  useEffect(() => {
    setSha256(null);
    setComputingHash(false);
    setCopiedKey(null);
    setRawBytes(null);
    setErrorText(null);
    setTextContent('');
    setIsTruncated(false);
    setCsvMode('table');

    if (!entry) return;

    let cancelled = false;
    let activeUrl: string | null = null;
    setKind('loading');

    (async () => {
      try {
        const bytes = await archive.getEntryBytes(entry);
        if (cancelled) return;
        setRawBytes(bytes);

        const ext = getExtension(entry.name);
        if (isImageFile(entry.name) && bytes.byteLength <= MAX_MEDIA_PREVIEW_BYTES) {
          const copy = new Uint8Array(bytes.byteLength);
          copy.set(bytes);
          activeUrl = URL.createObjectURL(new Blob([copy.buffer], { type: getMimeType(entry.name) }));
          setBlobUrl(activeUrl);
          setKind('image');
          return;
        }

        if (isAudioFile(entry.name) && bytes.byteLength <= MAX_MEDIA_PREVIEW_BYTES) {
          const copy = new Uint8Array(bytes.byteLength);
          copy.set(bytes);
          activeUrl = URL.createObjectURL(new Blob([copy.buffer], { type: getMimeType(entry.name) }));
          setBlobUrl(activeUrl);
          setKind('audio');
          return;
        }

        if (isVideoFile(entry.name) && bytes.byteLength <= MAX_MEDIA_PREVIEW_BYTES) {
          const copy = new Uint8Array(bytes.byteLength);
          copy.set(bytes);
          activeUrl = URL.createObjectURL(new Blob([copy.buffer], { type: getMimeType(entry.name) }));
          setBlobUrl(activeUrl);
          setKind('video');
          return;
        }

        if (isPdfFile(entry.name) && bytes.byteLength <= MAX_MEDIA_PREVIEW_BYTES) {
          const copy = new Uint8Array(bytes.byteLength);
          copy.set(bytes);
          activeUrl = URL.createObjectURL(new Blob([copy.buffer], { type: 'application/pdf' }));
          setBlobUrl(activeUrl);
          setKind('pdf');
          return;
        }

        if (isTextFile(entry.name) || looksLikeText(bytes)) {
          const truncated = bytes.byteLength > MAX_TEXT_PREVIEW_BYTES;
          const slice = truncated ? bytes.subarray(0, MAX_TEXT_PREVIEW_BYTES) : bytes;
          let decoded = new TextDecoder('utf-8', { fatal: false }).decode(slice);
          if (ext === 'json' && !truncated) {
            try {
              decoded = JSON.stringify(JSON.parse(decoded), null, 2);
            } catch {
              // Keep raw JSON text if malformed.
            }
          }
          setTextContent(decoded);
          setIsTruncated(truncated);
          setKind(isCsvFile(entry.name) ? 'csv' : 'text');
          return;
        }

        setKind('binary');
      } catch (err) {
        if (cancelled) return;
        if (err instanceof PasswordRequiredError) {
          setErrorText(err.message);
          setKind('error');
          onPasswordNeeded();
          return;
        }
        setErrorText(err instanceof Error ? err.message : 'Unable to preview this file.');
        setKind('error');
      }
    })();

    return () => {
      cancelled = true;
      if (activeUrl) {
        URL.revokeObjectURL(activeUrl);
      }
      setBlobUrl(null);
    };
  }, [archive, entry, onPasswordNeeded]);

  const csvRows = useMemo(() => {
    if (!entry || kind !== 'csv') return [];
    const delimiter = getExtension(entry.name) === 'tsv' ? '\t' : ',';
    return parseDelimitedText(textContent, delimiter, 60);
  }, [entry, kind, textContent]);

  const handleComputeHash = async () => {
    if (!entry || computingHash) return;
    setComputingHash(true);
    try {
      const bytes = rawBytes ?? (await archive.getEntryBytes(entry));
      const digest = await computeSha256Hex(bytes);
      setSha256(digest);
    } catch (err) {
      if (err instanceof PasswordRequiredError) {
        onPasswordNeeded();
      } else {
        setErrorText(err instanceof Error ? err.message : 'Failed to compute checksum.');
      }
    } finally {
      setComputingHash(false);
    }
  };

  const handleCopy = async (value: string, key: 'text' | 'hash') => {
    try {
      await navigator.clipboard.writeText(value);
      setCopiedKey(key);
      window.setTimeout(() => setCopiedKey(null), 1600);
    } catch {
      // Clipboard unavailable in restricted context.
    }
  };

  if (!entry) {
    const overallSavings = calculateSavingsPercent(archive.totalUncompressedSize, archive.fileSize);
    return (
      <div className="flex h-full flex-col justify-between p-6">
        <div>
          <h2 className="text-sm font-semibold text-[#111827] dark:text-[#F3F4F6]">
            Archive Summary
          </h2>
          <p className="mt-1 text-xs leading-relaxed text-[#525B6B] dark:text-[#9CA6B5]">
            Select any file from the list to inspect its contents, verify checksums, or download it individually.
          </p>

          <dl className="mt-6 divide-y divide-[#E4E7EC] border-y border-[#E4E7EC] text-sm dark:divide-[#222B38] dark:border-[#222B38]">
            <div className="flex items-center justify-between py-2.5">
              <dt className="text-[#525B6B] dark:text-[#9CA6B5]">Format</dt>
              <dd className="font-medium text-[#111827] dark:text-[#F3F4F6]">{archive.format}</dd>
            </div>
            <div className="flex items-center justify-between py-2.5">
              <dt className="text-[#525B6B] dark:text-[#9CA6B5]">Archive Size</dt>
              <dd className="font-mono text-xs text-[#111827] tabular-nums dark:text-[#F3F4F6]">
                {formatBytes(archive.fileSize)}
              </dd>
            </div>
            <div className="flex items-center justify-between py-2.5">
              <dt className="text-[#525B6B] dark:text-[#9CA6B5]">Uncompressed</dt>
              <dd className="font-mono text-xs text-[#111827] tabular-nums dark:text-[#F3F4F6]">
                {formatBytes(archive.totalUncompressedSize)}
              </dd>
            </div>
            {overallSavings !== null && overallSavings > 0 && (
              <div className="flex items-center justify-between py-2.5">
                <dt className="text-[#525B6B] dark:text-[#9CA6B5]">Space Saved</dt>
                <dd className="font-mono text-xs font-medium text-[#166534] tabular-nums dark:text-[#4ADE80]">
                  {overallSavings}%
                </dd>
              </div>
            )}
            <div className="flex items-center justify-between py-2.5">
              <dt className="text-[#525B6B] dark:text-[#9CA6B5]">Contents</dt>
              <dd className="text-[#111827] tabular-nums dark:text-[#F3F4F6]">
                {archive.fileCount} {archive.fileCount === 1 ? 'file' : 'files'}
                {archive.folderCount > 0 && ` · ${archive.folderCount} ${archive.folderCount === 1 ? 'folder' : 'folders'}`}
              </dd>
            </div>
            <div className="flex items-center justify-between py-2.5">
              <dt className="text-[#525B6B] dark:text-[#9CA6B5]">Encryption</dt>
              <dd className="text-[#111827] dark:text-[#F3F4F6]">
                {archive.isEncrypted ? 'Protected' : 'None'}
              </dd>
            </div>
          </dl>

          {archive.comment && (
            <div className="mt-6">
              <h3 className="text-xs font-semibold text-[#111827] dark:text-[#F3F4F6]">
                Archive Note
              </h3>
              <p className="mt-1.5 whitespace-pre-wrap text-xs leading-relaxed text-[#525B6B] dark:text-[#9CA6B5]">
                {archive.comment}
              </p>
            </div>
          )}
        </div>
      </div>
    );
  }

  const savings = calculateSavingsPercent(entry.size, entry.packedSize);

  return (
    <div className="flex h-full flex-col">
      {/* Inspector Header */}
      <div className="flex items-start justify-between gap-3 border-b border-[#E4E7EC] px-5 py-4 dark:border-[#222B38]">
        <div className="flex min-w-0 items-start gap-2.5">
          <FileIcon category={entry.category} className="mt-0.5 h-4 w-4 shrink-0" />
          <div className="min-w-0">
            <h2 className="truncate text-sm font-semibold text-[#111827] dark:text-[#F3F4F6]">
              {entry.name}
            </h2>
            <p className="mt-0.5 truncate text-xs text-[#525B6B] tabular-nums dark:text-[#9CA6B5]">
              {getTypeLabel(entry.name, false)} <span aria-hidden="true">·</span> {formatBytes(entry.size)}
              {savings !== null && savings > 0 && (
                <>
                  {' '}
                  <span aria-hidden="true">·</span> {savings}% smaller
                </>
              )}
            </p>
          </div>
        </div>

        {onCloseMobile && (
          <button
            type="button"
            onClick={onCloseMobile}
            aria-label="Close preview panel"
            className="rounded-md p-1.5 text-[#525B6B] hover:bg-[#F2F4F7] hover:text-[#111827] lg:hidden dark:text-[#9CA6B5] dark:hover:bg-[#1C2432] dark:hover:text-[#F3F4F6]"
          >
            <X className="h-4 w-4" />
          </button>
        )}
      </div>

      {/* Preview Body */}
      <div className="flex-1 overflow-auto px-5 py-4">
        {kind === 'loading' && (
          <div className="space-y-2.5 py-2" aria-label="Loading preview">
            <div className="h-3.5 w-3/4 animate-pulse rounded bg-[#E4E7EC] dark:bg-[#222B38]" />
            <div className="h-3.5 w-full animate-pulse rounded bg-[#E4E7EC] dark:bg-[#222B38]" />
            <div className="h-3.5 w-5/6 animate-pulse rounded bg-[#E4E7EC] dark:bg-[#222B38]" />
            <div className="h-3.5 w-2/3 animate-pulse rounded bg-[#E4E7EC] dark:bg-[#222B38]" />
          </div>
        )}

        {kind === 'error' && (
          <div className="rounded-lg border border-[#FECACA] bg-[#FEF2F2] p-4 text-xs leading-relaxed text-[#991B1B] dark:border-[#7F1D1D] dark:bg-[#2A1215] dark:text-[#FCA5A5]">
            {errorText ?? 'Unable to display a preview for this file.'}
          </div>
        )}

        {kind === 'image' && blobUrl && (
          <div className="overflow-hidden rounded-lg border border-[#E4E7EC] bg-[#F8F9FB] p-3 dark:border-[#222B38] dark:bg-[#0C1017]">
            <img
              src={blobUrl}
              alt={entry.name}
              referrerPolicy="no-referrer"
              className="mx-auto max-h-[320px] w-auto rounded object-contain"
            />
          </div>
        )}

        {kind === 'audio' && blobUrl && (
          <div className="rounded-lg border border-[#E4E7EC] bg-[#F8F9FB] p-4 dark:border-[#222B38] dark:bg-[#0C1017]">
            <audio controls src={blobUrl} className="w-full" />
          </div>
        )}

        {kind === 'video' && blobUrl && (
          <div className="overflow-hidden rounded-lg border border-[#E4E7EC] bg-[#000000] dark:border-[#222B38]">
            <video controls src={blobUrl} className="max-h-[300px] w-full" />
          </div>
        )}

        {kind === 'pdf' && blobUrl && (
          <div className="overflow-hidden rounded-lg border border-[#E4E7EC] dark:border-[#222B38]">
            <iframe
              title={`Preview of ${entry.name}`}
              src={blobUrl}
              className="h-[340px] w-full bg-white"
            />
          </div>
        )}

        {kind === 'csv' && (
          <div>
            <div className="mb-3 flex items-center justify-between gap-2">
              <div className="inline-flex rounded-md bg-[#F2F4F7] p-0.5 dark:bg-[#0C1017]">
                <button
                  type="button"
                  onClick={() => setCsvMode('table')}
                  className={`rounded px-2.5 py-1 text-xs font-medium transition-colors whitespace-nowrap ${
                    csvMode === 'table'
                      ? 'bg-[#FFFFFF] text-[#111827] shadow-sm dark:bg-[#1E2736] dark:text-[#F3F4F6]'
                      : 'text-[#525B6B] hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:text-[#F3F4F6]'
                  }`}
                >
                  Table
                </button>
                <button
                  type="button"
                  onClick={() => setCsvMode('raw')}
                  className={`rounded px-2.5 py-1 text-xs font-medium transition-colors whitespace-nowrap ${
                    csvMode === 'raw'
                      ? 'bg-[#FFFFFF] text-[#111827] shadow-sm dark:bg-[#1E2736] dark:text-[#F3F4F6]'
                      : 'text-[#525B6B] hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:text-[#F3F4F6]'
                  }`}
                >
                  Raw
                </button>
              </div>
              <button
                type="button"
                onClick={() => handleCopy(textContent, 'text')}
                className="inline-flex items-center gap-1 text-xs font-medium text-[#525B6B] hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:text-[#F3F4F6]"
              >
                {copiedKey === 'text' ? <Check className="h-3.5 w-3.5" /> : <Copy className="h-3.5 w-3.5" />}
                {copiedKey === 'text' ? 'Copied' : 'Copy'}
              </button>
            </div>

            {csvMode === 'table' && csvRows.length > 0 ? (
              <div>
                <div className="overflow-auto rounded-lg border border-[#E4E7EC] dark:border-[#222B38]">
                  <table className="w-full border-collapse text-left text-xs">
                    <thead className="bg-[#F8F9FB] dark:bg-[#0C1017]">
                      <tr>
                        {csvRows[0].map((head, idx) => (
                          <th
                            key={idx}
                            className="border-b border-[#E4E7EC] px-2.5 py-2 font-semibold text-[#111827] whitespace-nowrap dark:border-[#222B38] dark:text-[#F3F4F6]"
                          >
                            {head}
                          </th>
                        ))}
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-[#E4E7EC] bg-[#FFFFFF] dark:divide-[#222B38] dark:bg-[#131922]">
                      {csvRows.slice(1).map((row, rIdx) => (
                        <tr key={rIdx}>
                          {csvRows[0].map((_, cIdx) => (
                            <td
                              key={cIdx}
                              className="px-2.5 py-1.5 font-mono text-[11px] text-[#334155] tabular-nums whitespace-nowrap dark:text-[#CBD5E1]"
                            >
                              {row[cIdx] ?? ''}
                            </td>
                          ))}
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
                {csvRows[0].length > 4 && (
                  <p className="mt-1.5 text-[11px] text-[#64748B] dark:text-[#8E99A9]">
                    Scroll table horizontally to view all {csvRows[0].length} columns.
                  </p>
                )}
              </div>
            ) : (
              <pre className="max-h-[320px] overflow-auto rounded-lg border border-[#E4E7EC] bg-[#F8F9FB] p-3 font-mono text-[11px] leading-relaxed text-[#1E293B] dark:border-[#222B38] dark:bg-[#0C1017] dark:text-[#E2E8F0]">
                {textContent}
              </pre>
            )}
          </div>
        )}

        {kind === 'text' && (
          <div>
            <div className="mb-2 flex items-center justify-between">
              <span className="text-xs text-[#525B6B] dark:text-[#9CA6B5]">
                {isTruncated ? 'Showing first 200 KB' : 'Text preview'}
              </span>
              <button
                type="button"
                onClick={() => handleCopy(textContent, 'text')}
                className="inline-flex items-center gap-1 text-xs font-medium text-[#525B6B] hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:text-[#F3F4F6]"
              >
                {copiedKey === 'text' ? <Check className="h-3.5 w-3.5" /> : <Copy className="h-3.5 w-3.5" />}
                {copiedKey === 'text' ? 'Copied' : 'Copy'}
              </button>
            </div>
            <pre className="max-h-[340px] overflow-auto whitespace-pre-wrap break-words rounded-lg border border-[#E4E7EC] bg-[#F8F9FB] p-3 font-mono text-[11.5px] leading-relaxed text-[#1E293B] dark:border-[#222B38] dark:bg-[#0C1017] dark:text-[#E2E8F0]">
              {textContent || '(Empty file)'}
            </pre>
          </div>
        )}

        {kind === 'binary' && (
          <div className="rounded-lg border border-[#E4E7EC] bg-[#F8F9FB] px-4 py-6 text-center dark:border-[#222B38] dark:bg-[#0C1017]">
            <p className="text-xs font-medium text-[#111827] dark:text-[#F3F4F6]">
              No inline preview for {getTypeLabel(entry.name, false)} files
            </p>
            <p className="mt-1 text-xs text-[#525B6B] dark:text-[#9CA6B5]">
              Download the file directly or compute its SHA-256 checksum to verify integrity.
            </p>
          </div>
        )}

        {/* File Details Table */}
        <dl className="mt-5 divide-y divide-[#E4E7EC] border-y border-[#E4E7EC] text-xs dark:divide-[#222B38] dark:border-[#222B38]">
          <div className="flex items-start justify-between gap-4 py-2">
            <dt className="text-[#525B6B] shrink-0 dark:text-[#9CA6B5]">Path</dt>
            <dd className="break-all text-right font-mono text-[11px] text-[#111827] dark:text-[#F3F4F6]">
              {entry.path}
            </dd>
          </div>
          <div className="flex items-center justify-between gap-4 py-2">
            <dt className="text-[#525B6B] dark:text-[#9CA6B5]">Original Size</dt>
            <dd className="font-mono text-[11px] text-[#111827] tabular-nums dark:text-[#F3F4F6]">
              {formatBytes(entry.size)}
            </dd>
          </div>
          {entry.packedSize !== null && (
            <div className="flex items-center justify-between gap-4 py-2">
              <dt className="text-[#525B6B] dark:text-[#9CA6B5]">Packed Size</dt>
              <dd className="font-mono text-[11px] text-[#111827] tabular-nums dark:text-[#F3F4F6]">
                {formatBytes(entry.packedSize)}
              </dd>
            </div>
          )}
          <div className="flex items-center justify-between gap-4 py-2">
            <dt className="text-[#525B6B] dark:text-[#9CA6B5]">Modified</dt>
            <dd className="text-[#111827] tabular-nums dark:text-[#F3F4F6]">
              {formatShortDate(entry.modified)}
            </dd>
          </div>
          {entry.method && (
            <div className="flex items-center justify-between gap-4 py-2">
              <dt className="text-[#525B6B] dark:text-[#9CA6B5]">Method</dt>
              <dd className="text-[#111827] dark:text-[#F3F4F6]">{entry.method}</dd>
            </div>
          )}
          {entry.crcHex && (
            <div className="flex items-center justify-between gap-4 py-2">
              <dt className="text-[#525B6B] dark:text-[#9CA6B5]">CRC32</dt>
              <dd className="font-mono text-[11px] text-[#111827] dark:text-[#F3F4F6]">
                {entry.crcHex}
              </dd>
            </div>
          )}
        </dl>

        {/* Computed SHA-256 Digest */}
        {sha256 && (
          <div className="mt-4 rounded-lg border border-[#E4E7EC] bg-[#F8F9FB] p-3 dark:border-[#222B38] dark:bg-[#0C1017]">
            <div className="flex items-center justify-between gap-2">
              <span className="text-[11px] font-semibold text-[#111827] dark:text-[#F3F4F6]">
                SHA-256 Checksum
              </span>
              <button
                type="button"
                onClick={() => handleCopy(sha256, 'hash')}
                className="inline-flex items-center gap-1 text-[11px] font-medium text-[#1E3A5F] hover:underline dark:text-[#60A5FA]"
              >
                {copiedKey === 'hash' ? <Check className="h-3 w-3" /> : <Copy className="h-3 w-3" />}
                {copiedKey === 'hash' ? 'Copied' : 'Copy'}
              </button>
            </div>
            <p className="mt-1.5 break-all font-mono text-[11px] leading-relaxed text-[#334155] dark:text-[#CBD5E1]">
              {sha256}
            </p>
          </div>
        )}
      </div>

      {/* Inspector Footer Actions */}
      <div className="flex flex-col gap-2 border-t border-[#E4E7EC] px-5 py-4 sm:flex-row dark:border-[#222B38]">
        <button
          type="button"
          onClick={() => onDownloadEntry(entry)}
          className="inline-flex min-h-[40px] flex-1 items-center justify-center gap-2 rounded-md bg-[#1E3A5F] px-4 text-sm font-medium text-white transition-colors hover:bg-[#162C49] whitespace-nowrap dark:bg-[#254A78] dark:hover:bg-[#2D5990]"
        >
          <Download className="h-4 w-4" aria-hidden="true" />
          Download File
        </button>

        <button
          type="button"
          onClick={handleComputeHash}
          disabled={computingHash}
          className="inline-flex min-h-[40px] items-center justify-center gap-1.5 rounded-md border border-[#E4E7EC] bg-[#FFFFFF] px-3.5 text-sm font-medium text-[#111827] transition-colors hover:bg-[#F2F4F7] disabled:opacity-60 whitespace-nowrap dark:border-[#2A3546] dark:bg-[#131922] dark:text-[#F3F4F6] dark:hover:bg-[#1C2432]"
        >
          <ShieldCheck className="h-4 w-4" aria-hidden="true" />
          {computingHash ? 'Verifying...' : 'SHA-256'}
        </button>
      </div>
    </div>
  );
}
