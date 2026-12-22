using System.Text;
using System.Security.Cryptography;
using NZip.Native.Models;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Common.Zip;
using SharpCompress.Readers;
using SharpCompress.Writers;
using SharpCompress.Writers.SevenZip;
using SharpCompress.Writers.Zip;
using SharpCompress.Compressors.LZMA;

namespace NZip.Native.Services;

public sealed class ArchiveService
{
    private static ReaderOptions Options(string? password) =>
        string.IsNullOrEmpty(password) ? ReaderOptions.ForFilePath : ReaderOptions.ForFilePath.WithPassword(password);

    public IReadOnlyList<ArchiveItem> ListEntries(string path, string? password = null)
    {
        using var archive = ArchiveFactory.OpenArchive(path, Options(password));
        return archive.Entries.Select(entry =>
        {
            var key = NormalizeKey(entry.Key);
            var name = key.TrimEnd('/').Split('/').LastOrDefault() ?? key;
            var ext = Path.GetExtension(name).TrimStart('.');
            return new ArchiveItem
            {
                Key = key, Name = name, RelativePath = key,
                IsDirectory = entry.IsDirectory, IsEncrypted = entry.IsEncrypted,
                Size = entry.Size, CompressedSize = entry.CompressedSize,
                Modified = entry.LastModifiedTime,
                TypeText = entry.IsDirectory ? "Folder" : (ext.Length > 0 ? ext.ToUpperInvariant() : "File"),
                Icon = ArchiveItem.GetIcon(key, entry.IsDirectory)
            };
        }).OrderByDescending(x => x.IsDirectory).ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public void Extract(string archivePath, string destination, IReadOnlyCollection<string>? selected,
        string? password, Action<int, string>? progress, CancellationToken token = default)
    {
#if WINDOWS
        if ((selected is null || selected.Count == 0) &&
            string.IsNullOrWhiteSpace(password) &&
            NativeArchiveEngine.TryExtractArchive(archivePath, destination))
        {
            progress?.Invoke(100, "Native archive extraction complete");
            return;
        }
#endif
        Directory.CreateDirectory(destination);
        var root = Path.GetFullPath(destination);
        if (IsReparsePoint(root))
            throw new InvalidDataException("The selected destination cannot be a symbolic link or reparse point.");
        if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;
        using var archive = ArchiveFactory.OpenArchive(archivePath, Options(password));
        var files = archive.Entries.Where(entry => !entry.IsDirectory).ToList();

        foreach (var folder in archive.Entries.Where(entry => entry.IsDirectory && IsSelected(entry.Key, selected)))
        {
            token.ThrowIfCancellationRequested();
            var folderPath = GetSafePath(root, folder.Key);
            EnsureNoReparsePoint(root, folderPath, includeLeaf: true);
            Directory.CreateDirectory(folderPath);
            EnsureNoReparsePoint(root, folderPath, includeLeaf: true);
        }

        var total = Math.Max(1, files.Count(entry => IsSelected(entry.Key, selected)));
        var completed = 0;

        if (archive.IsSolid || archive.Type == ArchiveType.SevenZip)
        {
            using var reader = archive.ExtractAllEntries();
            while (reader.MoveToNextEntry())
            {
                token.ThrowIfCancellationRequested();
                var current = reader.Entry;
                if (current.IsDirectory) continue;
                using var input = reader.OpenEntryStream();
                if (IsSelected(current.Key, selected))
                {
                    var target = GetSafePath(root, current.Key);
                    WriteEntryAtomically(root, target, input, token);
                    completed++;
                    progress?.Invoke((int)Math.Round(completed * 100d / total), Path.GetFileName(current.Key));
                }
                else input.CopyTo(Stream.Null, 131072);
            }
        }
        else
        {
            foreach (var entry in files.Where(entry => IsSelected(entry.Key, selected)))
            {
                token.ThrowIfCancellationRequested();
                var target = GetSafePath(root, entry.Key);
                using var input = entry.OpenEntryStream();
                WriteEntryAtomically(root, target, input, token);
                completed++;
                progress?.Invoke((int)Math.Round(completed * 100d / total), Path.GetFileName(entry.Key));
            }
        }
        progress?.Invoke(100, "Extraction complete");
    }

    public void Test(string path, string? password, Action<int, string>? progress, CancellationToken token = default)
    {
#if WINDOWS
        if (string.IsNullOrWhiteSpace(password) && NativeArchiveEngine.TryVerifyArchive(path))
        {
            progress?.Invoke(100, "Native CRC/integrity verification passed");
            return;
        }
#endif
        using var archive = ArchiveFactory.OpenArchive(path, Options(password));
        var files = archive.Entries.Where(entry => !entry.IsDirectory).ToList();
        var total = Math.Max(1, files.Count);
        var completed = 0;
        if (archive.IsSolid || archive.Type == ArchiveType.SevenZip)
        {
            using var reader = archive.ExtractAllEntries();
            while (reader.MoveToNextEntry())
            {
                token.ThrowIfCancellationRequested();
                if (reader.Entry.IsDirectory) continue;
                using var data = reader.OpenEntryStream();
                data.CopyTo(Stream.Null, 131072);
                completed++;
                progress?.Invoke((int)Math.Round(completed * 100d / total), Path.GetFileName(reader.Entry.Key));
            }
        }
        else
        {
            foreach (var entry in files)
            {
                token.ThrowIfCancellationRequested();
                using var data = entry.OpenEntryStream();
                data.CopyTo(Stream.Null, 131072);
                completed++;
                progress?.Invoke((int)Math.Round(completed * 100d / total), Path.GetFileName(entry.Key));
            }
        }
        progress?.Invoke(100, "Integrity test passed");
    }

    public void CreateTarArchive(IReadOnlyList<string> sourceFiles, string outputPath,
        int compression, string? baseDirectory = null)
    {
#if WINDOWS
        if (NativeArchiveEngine.TryCreateTarArchive(sourceFiles, outputPath, compression, baseDirectory))
            return;
        throw new InvalidOperationException("The NZip native archive engine is not available.");
#else
        throw new PlatformNotSupportedException("Native TAR creation is currently available on Windows only.");
#endif
    }

    public void CreateZstdFile(string inputPath, string outputPath, int level = 3)
    {
#if WINDOWS
        if (NativeArchiveEngine.TryCreateZstdFile(inputPath, outputPath, level))
            return;
        throw new InvalidOperationException("The NZip native archive engine is not available.");
#else
        throw new PlatformNotSupportedException("Native Zstandard creation is currently available on Windows only.");
#endif
    }

    public void CreateBzip2File(string inputPath, string outputPath, uint level = 6)
    {
#if WINDOWS
        if (NativeArchiveEngine.TryCreateBzip2File(inputPath, outputPath, level))
            return;
        throw new InvalidOperationException("The NZip native archive engine is not available.");
#else
        throw new PlatformNotSupportedException("Native BZIP2 creation is currently available on Windows only.");
#endif
    }

    public void CreateXzFile(string inputPath, string outputPath, uint level = 6)
    {
#if WINDOWS
        if (NativeArchiveEngine.TryCreateXzFile(inputPath, outputPath, level))
            return;
        throw new InvalidOperationException("The NZip native archive engine is not available.");
#else
        throw new PlatformNotSupportedException("Native XZ creation is currently available on Windows only.");
#endif
    }

    public void CreateRecoveryFile(string archivePath, string recoveryPath)
    {
#if WINDOWS
        if (NativeArchiveEngine.TryCreateRecoveryFile(archivePath, recoveryPath))
            return;
        throw new InvalidOperationException("The NZip native archive engine is not available.");
#else
        throw new PlatformNotSupportedException("Recovery records are currently available on Windows only.");
#endif
    }

    public void RepairArchive(string archivePath, string recoveryPath, string outputPath)
    {
#if WINDOWS
        if (NativeArchiveEngine.TryRepairArchive(archivePath, recoveryPath, outputPath))
            return;
        throw new InvalidOperationException("The NZip native archive engine is not available.");
#else
        throw new PlatformNotSupportedException("Archive repair is currently available on Windows only.");
#endif
    }

    public uint SplitArchive(string archivePath, ulong volumeSize)
    {
#if WINDOWS
        return NativeArchiveEngine.SplitArchive(archivePath, volumeSize);
#else
        throw new PlatformNotSupportedException("Archive splitting is currently available on Windows only.");
#endif
    }

    public void JoinArchiveVolumes(string firstVolumePath, string outputPath)
    {
#if WINDOWS
        if (NativeArchiveEngine.TryJoinArchiveVolumes(firstVolumePath, outputPath))
            return;
        throw new InvalidOperationException("The NZip native archive engine is not available.");
#else
        throw new PlatformNotSupportedException("Archive joining is currently available on Windows only.");
#endif
    }

    public string ComputeSha256(string filePath)
    {
#if WINDOWS
        return NativeArchiveEngine.GetSha256(filePath);
#else
        using var input = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();
#endif
    }

    public bool VerifySha256(string filePath, string expectedHex)
    {
#if WINDOWS
        return NativeArchiveEngine.VerifySha256Hash(filePath, expectedHex);
#else
        return string.Equals(ComputeSha256(filePath), expectedHex.Trim(), StringComparison.OrdinalIgnoreCase);
#endif
    }

    public string ReadTextEntry(string path, string key, string? password = null, int maxBytes = 262144)
    {
        using var archive = ArchiveFactory.OpenArchive(path, Options(password));
        var entry = archive.Entries.FirstOrDefault(item => string.Equals(NormalizeKey(item.Key), NormalizeKey(key), StringComparison.Ordinal));
        if (entry is null || entry.IsDirectory) throw new InvalidOperationException("The selected file is not available.");
        using var source = entry.OpenEntryStream();
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        while (memory.Length <= maxBytes)
        {
            var read = source.Read(buffer, 0, Math.Min(buffer.Length, maxBytes + 1 - (int)memory.Length));
            if (read <= 0) break;
            memory.Write(buffer, 0, read);
        }
        var bytes = memory.ToArray();
        if (LooksBinary(bytes))
            return "This file appears to contain binary data and cannot be previewed as plain text.";

        var text = DecodeText(bytes);
        if (source.ReadByte() != -1 || bytes.Length > maxBytes)
            text += Environment.NewLine + Environment.NewLine + "[Preview truncated]";
        return text;
    }

    private static bool LooksBinary(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) return false;

        // UTF-16 and UTF-32 text deliberately contain zero bytes.
        if (bytes.Length >= 4 &&
            ((bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0xFE && bytes[3] == 0xFF) ||
             (bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00)))
            return false;
        if (bytes.Length >= 2 &&
            ((bytes[0] == 0xFF && bytes[1] == 0xFE) ||
             (bytes[0] == 0xFE && bytes[1] == 0xFF)))
            return false;
        if (bytes.Contains((byte)0)) return true;

        var sampleLength = Math.Min(bytes.Length, 8192);
        var controlCount = 0;
        for (var index = 0; index < sampleLength; index++)
        {
            var value = bytes[index];
            if (value < 0x20 && value is not (0x09 or 0x0A or 0x0C or 0x0D))
                controlCount++;
        }

        return controlCount > sampleLength / 20;
    }

    private static string DecodeText(byte[] bytes)
    {
        if (bytes.Length >= 4 &&
            bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0xFE && bytes[3] == 0xFF)
            return new UTF32Encoding(bigEndian: true, byteOrderMark: true).GetString(bytes);

        if (bytes.Length >= 4 &&
            bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00)
            return new UTF32Encoding(bigEndian: false, byteOrderMark: true).GetString(bytes);

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);

        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                .GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            // A number of legacy text documents in archives use Windows-1252.
            return Encoding.Latin1.GetString(bytes);
        }
    }

    public void CreateArchive(IReadOnlyList<string> sourceFiles, string outputPath, bool sevenZip,
        Action<int, string>? progress, string? baseDirectory = null, string? password = null,
        CancellationToken token = default)
    {
        var files = sourceFiles.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (files.Count == 0) throw new InvalidOperationException("Select at least one file.");
#if WINDOWS
        if (string.IsNullOrWhiteSpace(password) &&
            NativeArchiveEngine.TryCreateArchive(files, outputPath, sevenZip, baseDirectory))
        {
            progress?.Invoke(100, sevenZip ? "Native 7Z archive created" : "Native ZIP archive created");
            return;
        }
#endif
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        using var output = new FileStream(outputPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 131072, FileOptions.SequentialScan);
        IWriter writer;
        if (sevenZip)
        {
            var options = new SevenZipWriterOptions(CompressionType.LZMA2)
            {
                CompressHeader = true,
                LzmaProperties = new LzmaEncoderProperties(),
                Password = string.IsNullOrWhiteSpace(password) ? null : password,
                EncryptHeader = !string.IsNullOrWhiteSpace(password)
            };
            writer = WriterFactory.OpenWriter(output, ArchiveType.SevenZip, options);
        }
        else
        {
            var options = new ZipWriterOptions(CompressionType.Deflate)
            {
                CompressionLevel = 6,
                UseZip64 = true,
                Password = string.IsNullOrWhiteSpace(password) ? null : password,
                EncryptionType = string.IsNullOrWhiteSpace(password)
                    ? ZipEncryptionType.None
                    : ZipEncryptionType.Aes256
            };
            writer = WriterFactory.OpenWriter(output, ArchiveType.Zip, options);
        }

        using (writer)
        {
            for (var index = 0; index < files.Count; index++)
            {
                token.ThrowIfCancellationRequested();
                var path = files[index];
                using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, FileOptions.SequentialScan);
                var entryName = string.IsNullOrWhiteSpace(baseDirectory)
                    ? Path.GetFileName(path)
                    : Path.GetRelativePath(baseDirectory, path);
                entryName = entryName.Replace('\\', '/').TrimStart('/');
                if (entryName.Split('/').Any(segment => segment is "." or ".." || segment.Contains(':')))
                    throw new InvalidDataException("The selected files contain an unsafe relative path.");
                writer.Write(entryName, source, File.GetLastWriteTimeUtc(path));
                progress?.Invoke((int)Math.Round((index + 1) * 100d / files.Count), Path.GetFileName(path));
            }
        }
        progress?.Invoke(100, "Archive created");
    }

    private static bool IsSelected(string key, IReadOnlyCollection<string>? selected)
    {
        if (selected is null || selected.Count == 0) return true;
        var normalized = NormalizeKey(key);
        foreach (var selectedKey in selected)
        {
            var candidate = NormalizeKey(selectedKey);
            if (string.Equals(normalized, candidate, StringComparison.OrdinalIgnoreCase)) return true;
            if (candidate.EndsWith('/') && normalized.StartsWith(candidate, StringComparison.OrdinalIgnoreCase)) return true;
            if (normalized.StartsWith(candidate.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static string NormalizeKey(string? key) => (key ?? string.Empty).Replace('\\', '/');

    private static string GetSafePath(string root, string key)
    {
        var normalized = NormalizeKey(key);
        if (string.IsNullOrWhiteSpace(normalized) || normalized.StartsWith('/') || Path.IsPathRooted(normalized))
            throw new InvalidDataException("The archive contains an absolute or empty file path.");

        var trimmed = normalized.TrimEnd('/');
        var segments = trimmed.Split('/');
        if (segments.Length == 0 || segments.Any(segment =>
            string.IsNullOrEmpty(segment) ||
            segment is "." or ".." ||
            segment.Contains(':') ||
            segment.EndsWith('.') ||
            segment.EndsWith(' ') ||
            segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            IsWindowsDeviceName(segment)))
            throw new InvalidDataException("The archive contains an unsafe file path.");

        var rootFull = Path.GetFullPath(root);
        var target = Path.GetFullPath(Path.Combine(rootFull, Path.Combine(segments)));
        var rootPrefix = rootFull.EndsWith(Path.DirectorySeparatorChar)
            ? rootFull
            : rootFull + Path.DirectorySeparatorChar;
        if (!target.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The archive contains a path outside the selected folder.");

        EnsureNoReparsePoint(rootFull, target, includeLeaf: false);
        return target;
    }

    private static bool IsWindowsDeviceName(string segment)
    {
        var baseName = segment.Split('.')[0];
        var upper = baseName.ToUpperInvariant();
        return upper is "CON" or "PRN" or "AUX" or "NUL" ||
            (upper.Length == 4 &&
             (upper.StartsWith("COM", StringComparison.Ordinal) || upper.StartsWith("LPT", StringComparison.Ordinal)) &&
             upper[3] is >= '1' and <= '9');
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static void EnsureNoReparsePoint(string root, string target, bool includeLeaf)
    {
        var rootFull = Path.GetFullPath(root);
        if (IsReparsePoint(rootFull))
            throw new InvalidDataException("Extraction cannot follow a symbolic link or reparse point.");

        var targetFull = Path.GetFullPath(target);
        var relative = Path.GetRelativePath(rootFull, targetFull);
        if (Path.IsPathRooted(relative) ||
            relative == ".." ||
            relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("The extraction path escapes the selected destination.");

        var segments = relative.Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries);
        var current = rootFull;

        for (var index = 0; index < segments.Length; index++)
        {
            var isLeaf = index == segments.Length - 1;
            if (isLeaf && !includeLeaf) break;

            current = Path.Combine(current, segments[index]);
            if (IsReparsePoint(current))
                throw new InvalidDataException("Extraction cannot write through a symbolic link or reparse point.");

            if (index < segments.Length - 1 && (File.Exists(current) || Directory.Exists(current)) &&
                !Directory.Exists(current))
                throw new InvalidDataException("An existing file blocks an archive directory path.");
        }
    }

    private static void WriteEntryAtomically(string root, string target, Stream source, CancellationToken token)
    {
        var parent = Path.GetDirectoryName(target)
            ?? throw new InvalidDataException("The archive entry has no parent directory.");

        EnsureNoReparsePoint(root, parent, includeLeaf: true);
        Directory.CreateDirectory(parent);
        EnsureNoReparsePoint(root, parent, includeLeaf: true);
        EnsureNoReparsePoint(root, target, includeLeaf: true);
        if (Directory.Exists(target))
            throw new InvalidDataException("An archive file conflicts with an existing directory.");

        var temporary = Path.Combine(parent, $".nzip-{Guid.NewGuid():N}.partial");
        try
        {
            using (var output = new FileStream(
                temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                1024 * 1024, FileOptions.SequentialScan))
            {
                Copy(source, output, token);
                output.Flush(flushToDisk: true);
            }

            token.ThrowIfCancellationRequested();
            EnsureNoReparsePoint(root, target, includeLeaf: true);

            // Same-directory rename commits the completed file atomically.
            // Existing regular files retain the current NZip overwrite behavior.
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
            catch
            {
                // Preserve the original extraction exception; stale .partial
                // files can be cleaned on the next NZip launch.
            }
        }
    }

    private static void Copy(Stream source, Stream destination, CancellationToken token)
    {
        var buffer = new byte[1024 * 1024];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            token.ThrowIfCancellationRequested();
            destination.Write(buffer, 0, read);
        }
    }
}
