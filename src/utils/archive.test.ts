import test from 'node:test';
import assert from 'node:assert/strict';
import {
  buildFlatRows,
  buildFolderRows,
  getBaseName,
  getBreadcrumbs,
  getExtension,
  getParentPath,
  isPathInsideFolder,
  sanitizeArchivePath,
} from './archivePaths';
import {
  calculateSavingsPercent,
  classifyFile,
  formatBytes,
  looksLikeText,
  parseDelimitedText,
  sortBrowserRows,
} from './formatters';
import { detectArchiveFormat, isSupportedExtension } from './archiveFormats';
import { parseTarBuffer } from './tarParser';
import type { ArchiveEntry } from '../types/archive';

function writeTarString(buf: Uint8Array, offset: number, length: number, value: string): void {
  const bytes = new TextEncoder().encode(value);
  buf.set(bytes.subarray(0, length), offset);
}

function createSyntheticTar(files: Array<{ name: string; content: string; isDir?: boolean }>): Uint8Array {
  const blocks: Uint8Array[] = [];
  const encoder = new TextEncoder();

  for (const item of files) {
    const data = item.isDir ? new Uint8Array(0) : encoder.encode(item.content);
    const header = new Uint8Array(512);
    writeTarString(header, 0, 100, item.name);
    writeTarString(header, 100, 8, '0000755\0');
    writeTarString(header, 124, 12, data.byteLength.toString(8).padStart(11, '0') + '\0');
    writeTarString(header, 136, 12, Math.floor(1700000000).toString(8).padStart(11, '0') + '\0');
    header[156] = item.isDir ? '5'.charCodeAt(0) : '0'.charCodeAt(0);
    writeTarString(header, 257, 6, 'ustar\0');
    blocks.push(header);

    if (data.byteLength > 0) {
      const paddedLen = Math.ceil(data.byteLength / 512) * 512;
      const body = new Uint8Array(paddedLen);
      body.set(data);
      blocks.push(body);
    }
  }

  // Two zero blocks mark end-of-archive in POSIX TAR.
  blocks.push(new Uint8Array(1024));

  const total = blocks.reduce((sum, b) => sum + b.byteLength, 0);
  const result = new Uint8Array(total);
  let pos = 0;
  for (const b of blocks) {
    result.set(b, pos);
    pos += b.byteLength;
  }
  return result;
}

test('sanitizeArchivePath neutralizes Zip-Slip traversal and normalizes slashes', () => {
  assert.equal(sanitizeArchivePath('../../etc/passwd'), 'etc/passwd');
  assert.equal(sanitizeArchivePath('C:\\Users\\Alice\\..\\Bob\\file.txt'), 'Users/Bob/file.txt');
  assert.equal(sanitizeArchivePath('/leading/slash//dir/./doc.pdf'), 'leading/slash/dir/doc.pdf');
  assert.equal(sanitizeArchivePath('safe/nested\0/report.csv'), 'safe/nested/report.csv');
});

test('path helpers extract base names, extensions, parents, and breadcrumbs', () => {
  assert.equal(getBaseName('Reports/2026/summary.csv'), 'summary.csv');
  assert.equal(getBaseName('Reports/2026/'), '2026');
  assert.equal(getExtension('Reports/summary.CSV'), 'csv');
  assert.equal(getExtension('.gitignore'), '');
  assert.equal(getParentPath('Reports/2026/summary.csv'), 'Reports/2026');
  assert.equal(getParentPath('summary.csv'), '');
  assert.deepEqual(getBreadcrumbs('bundle.rar', 'Reports/Q4'), [
    { label: 'bundle.rar', path: '' },
    { label: 'Reports', path: 'Reports' },
    { label: 'Q4', path: 'Reports/Q4' },
  ]);
  assert.equal(isPathInsideFolder('Reports/Q4/a.csv', 'Reports'), true);
  assert.equal(isPathInsideFolder('Reports2/a.csv', 'Reports'), false);
});

test('buildFolderRows synthesizes implicit folders and aggregates sizes cleanly', () => {
  const entries: ArchiveEntry[] = [
    {
      path: 'readme.md',
      rawName: 'readme.md',
      name: 'readme.md',
      isDirectory: false,
      size: 100,
      packedSize: 50,
      modified: new Date('2026-01-01T00:00:00Z'),
      encrypted: false,
      crcHex: 'AAAAAAAA',
      method: 'Deflate',
      category: 'document',
    },
    {
      path: 'Docs/Q4/report.pdf',
      rawName: 'Docs/Q4/report.pdf',
      name: 'report.pdf',
      isDirectory: false,
      size: 1024,
      packedSize: 600,
      modified: new Date('2026-02-01T00:00:00Z'),
      encrypted: false,
      crcHex: 'BBBBBBBB',
      method: 'Deflate',
      category: 'document',
    },
    {
      path: 'Docs/notes.txt',
      rawName: 'Docs/notes.txt',
      name: 'notes.txt',
      isDirectory: false,
      size: 256,
      packedSize: 120,
      modified: new Date('2026-03-01T00:00:00Z'),
      encrypted: true,
      crcHex: 'CCCCCCCC',
      method: 'Deflate',
      category: 'document',
    },
  ];

  const root = buildFolderRows(entries, '');
  assert.equal(root.length, 2);
  const docsFolder = root.find((r) => r.name === 'Docs');
  assert.ok(docsFolder);
  assert.equal(docsFolder.isDirectory, true);
  assert.equal(docsFolder.size, 1280);
  assert.equal(docsFolder.packedSize, 720);
  assert.equal(docsFolder.itemCount, 2);
  assert.equal(docsFolder.encrypted, true);

  const insideDocs = buildFolderRows(entries, 'Docs');
  assert.equal(insideDocs.length, 2);
  assert.equal(insideDocs.some((r) => r.isDirectory && r.name === 'Q4'), true);
  assert.equal(insideDocs.some((r) => !r.isDirectory && r.name === 'notes.txt'), true);

  const flat = buildFlatRows(entries);
  assert.equal(flat.length, 3);
});

test('formatBytes, savings percent, classification, CSV parser, and sorting work accurately', () => {
  assert.equal(formatBytes(0), '0 B');
  assert.equal(formatBytes(512), '512 B');
  assert.equal(formatBytes(1536), '1.50 KB');
  assert.equal(formatBytes(5 * 1024 * 1024), '5.00 MB');
  assert.equal(calculateSavingsPercent(1000, 350), 65);
  assert.equal(calculateSavingsPercent(0, 0), null);
  assert.equal(classifyFile('photo.webp', false), 'image');
  assert.equal(classifyFile('budget.csv', false), 'spreadsheet');
  assert.equal(classifyFile('main.ts', false), 'code');

  const csvRows = parseDelimitedText('Name,Note\n"Ada, Lovelace","Line 1"\nGrace,Compiler');
  assert.deepEqual(csvRows, [
    ['Name', 'Note'],
    ['Ada, Lovelace', 'Line 1'],
    ['Grace', 'Compiler'],
  ]);

  assert.equal(looksLikeText(new TextEncoder().encode('Hello formal world\n')), true);
  assert.equal(looksLikeText(new Uint8Array([0, 1, 2, 3, 255])), false);

  const sorted = sortBrowserRows(
    [
      { id: '1', path: 'z.txt', name: 'z.txt', isDirectory: false, category: 'document', size: 10, packedSize: 5, modified: null, encrypted: false },
      { id: '2', path: 'dir', name: 'dir', isDirectory: true, category: 'folder', size: 500, packedSize: 300, modified: null, encrypted: false },
      { id: '3', path: 'a.txt', name: 'a.txt', isDirectory: false, category: 'document', size: 200, packedSize: 100, modified: null, encrypted: false },
    ],
    'size',
    'desc'
  );
  assert.equal(sorted[0].name, 'dir');
  assert.equal(sorted[1].name, 'a.txt');
  assert.equal(sorted[2].name, 'z.txt');
});

test('detectArchiveFormat identifies RAR4, RAR5, ZIP, GZIP, 7Z, and TAR via magic bytes', () => {
  assert.equal(detectArchiveFormat(new Uint8Array([0x52, 0x61, 0x72, 0x21, 0x1a, 0x07, 0x00]), 'x.bin'), 'RAR');
  assert.equal(detectArchiveFormat(new Uint8Array([0x52, 0x61, 0x72, 0x21, 0x1a, 0x07, 0x01, 0x00]), 'x.bin'), 'RAR5');
  assert.equal(detectArchiveFormat(new Uint8Array([0x50, 0x4b, 0x03, 0x04]), 'x.bin'), 'ZIP');
  assert.equal(detectArchiveFormat(new Uint8Array([0x1f, 0x8b, 0x08, 0x00]), 'backup.tar.gz'), 'TAR.GZ');
  assert.equal(detectArchiveFormat(new Uint8Array([0x1f, 0x8b, 0x08, 0x00]), 'notes.txt.gz'), 'GZIP');
  assert.equal(detectArchiveFormat(new Uint8Array([0x37, 0x7a, 0xbc, 0xaf, 0x27, 0x1c]), 'archive.7z'), '7Z');
  assert.equal(detectArchiveFormat(createSyntheticTar([{ name: 'a.txt', content: 'hi' }]), 'x.bin'), 'TAR');
  assert.equal(detectArchiveFormat(new Uint8Array([0x01, 0x02, 0x03]), 'mystery.dat'), 'UNKNOWN');
});

test('parseTarBuffer decodes nested files, directories, and exact content slices', () => {
  const tar = createSyntheticTar([
    { name: 'project/', content: '', isDir: true },
    { name: 'project/hello.txt', content: 'Hello TAR Archive!' },
    { name: '../evil.txt', content: 'Sanitized safely' },
  ]);

  const entries = parseTarBuffer(tar);
  assert.equal(entries.length, 3);
  assert.equal(entries[0].isDirectory, true);
  assert.equal(entries[0].path, 'project');

  assert.equal(entries[1].path, 'project/hello.txt');
  assert.equal(new TextDecoder().decode(entries[1].cachedBytes), 'Hello TAR Archive!');

  assert.equal(entries[2].path, 'evil.txt');
  assert.equal(new TextDecoder().decode(entries[2].cachedBytes), 'Sanitized safely');
});


test('supported archive extensions match formats the application can open', () => {
  assert.equal(isSupportedExtension('backup.rar'), true);
  assert.equal(isSupportedExtension('documents.zip'), true);
  assert.equal(isSupportedExtension('source.tar.gz'), true);
  assert.equal(isSupportedExtension('logs.tgz'), true);
  assert.equal(isSupportedExtension('compressed.gz'), true);
  assert.equal(isSupportedExtension('unsupported.7z'), false);
});
