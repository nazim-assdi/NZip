#if WINDOWS
using System.Runtime.InteropServices;
using System.Text;

namespace NZip.Native.Services;

/// <summary>
/// Windows adapter for the Rust archive engine. Password-protected archives
/// continue through SharpCompress until the native encrypted paths are
/// independently validated.
/// </summary>
internal static class NativeArchiveEngine
{
    private const int Success = 0;
    private const int Error = 1;
    private const int CompatibilityFallback = 2;

    [DllImport("nzip_engine", EntryPoint = "nzip_extract_zip", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ExtractZip(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string destination);

    [DllImport("nzip_engine", EntryPoint = "nzip_extract_7z", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Extract7z(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string destination);

    [DllImport("nzip_engine", EntryPoint = "nzip_extract_tar", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ExtractTar(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string destination,
        uint compression);

    [DllImport("nzip_engine", EntryPoint = "nzip_extract_gzip_file", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ExtractGzipFile(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string destination);

    [DllImport("nzip_engine", EntryPoint = "nzip_extract_zstd_file", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ExtractZstdFile(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string destination);

    [DllImport("nzip_engine", EntryPoint = "nzip_extract_bzip2_file", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ExtractBzip2File(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string destination);

    [DllImport("nzip_engine", EntryPoint = "nzip_extract_xz_file", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ExtractXzFile(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string destination);

    [DllImport("nzip_engine", EntryPoint = "nzip_extract_cab", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ExtractCab(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string destination);

    [DllImport("nzip_engine", EntryPoint = "nzip_extract_iso", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ExtractIso(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string destination);

    [DllImport("nzip_engine", EntryPoint = "nzip_create_zip", CallingConvention = CallingConvention.Cdecl)]
    private static extern int CreateZip(
        [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPUTF8Str, SizeParamIndex = 1)] string[] sourcePaths,
        nuint sourceCount,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string outputPath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? baseDirectory);

    [DllImport("nzip_engine", EntryPoint = "nzip_create_7z", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Create7z(
        [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPUTF8Str, SizeParamIndex = 1)] string[] sourcePaths,
        nuint sourceCount,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string outputPath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? baseDirectory);

    [DllImport("nzip_engine", EntryPoint = "nzip_create_tar", CallingConvention = CallingConvention.Cdecl)]
    private static extern int CreateTar(
        [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPUTF8Str, SizeParamIndex = 1)] string[] sourcePaths,
        nuint sourceCount,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string outputPath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? baseDirectory,
        uint compression);

    [DllImport("nzip_engine", EntryPoint = "nzip_create_zstd_file", CallingConvention = CallingConvention.Cdecl)]
    private static extern int CreateZstdFile(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string inputPath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string outputPath,
        int level);

    [DllImport("nzip_engine", EntryPoint = "nzip_create_bzip2_file", CallingConvention = CallingConvention.Cdecl)]
    private static extern int CreateBzip2File(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string inputPath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string outputPath,
        uint level);

    [DllImport("nzip_engine", EntryPoint = "nzip_create_xz_file", CallingConvention = CallingConvention.Cdecl)]
    private static extern int CreateXzFile(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string inputPath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string outputPath,
        uint level);

    [DllImport("nzip_engine", EntryPoint = "nzip_create_recovery_file", CallingConvention = CallingConvention.Cdecl)]
    private static extern int CreateRecoveryFile(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string recoveryPath);

    [DllImport("nzip_engine", EntryPoint = "nzip_repair_archive", CallingConvention = CallingConvention.Cdecl)]
    private static extern int RepairArchive(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string recoveryPath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string outputPath);

    [DllImport("nzip_engine", EntryPoint = "nzip_split_archive", CallingConvention = CallingConvention.Cdecl)]
    private static extern int SplitArchive(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath,
        ulong volumeSize,
        out uint outputCount);

    [DllImport("nzip_engine", EntryPoint = "nzip_join_archive_volumes", CallingConvention = CallingConvention.Cdecl)]
    private static extern int JoinArchiveVolumes(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string firstVolumePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string outputPath);

    [DllImport("nzip_engine", EntryPoint = "nzip_verify_zip", CallingConvention = CallingConvention.Cdecl)]
    private static extern int VerifyZip([MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath);

    [DllImport("nzip_engine", EntryPoint = "nzip_verify_7z", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Verify7z([MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath);

    [DllImport("nzip_engine", EntryPoint = "nzip_sha256_file", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Sha256File(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string filePath,
        [Out] byte[] outputHex,
        nuint outputCapacity);

    [DllImport("nzip_engine", EntryPoint = "nzip_verify_sha256", CallingConvention = CallingConvention.Cdecl)]
    private static extern int VerifySha256(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string filePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string expectedHex);

    [DllImport("nzip_engine", EntryPoint = "nzip_last_error_message", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr LastErrorMessage();

    public static bool TryExtractArchive(string archivePath, string destination)
    {
        var file = archivePath.ToLowerInvariant();
        if (file.EndsWith(".tar.gz", StringComparison.Ordinal) ||
            file.EndsWith(".tgz", StringComparison.Ordinal))
            return Invoke(() => ExtractTar(archivePath, destination, 1), "TAR.GZ extraction");
        if (file.EndsWith(".tar.zst", StringComparison.Ordinal) ||
            file.EndsWith(".tzst", StringComparison.Ordinal))
            return Invoke(() => ExtractTar(archivePath, destination, 2), "TAR.ZST extraction");
        if (file.EndsWith(".tar.bz2", StringComparison.Ordinal) ||
            file.EndsWith(".tbz2", StringComparison.Ordinal) ||
            file.EndsWith(".tbz", StringComparison.Ordinal))
            return Invoke(() => ExtractTar(archivePath, destination, 3), "TAR.BZ2 extraction");
        if (file.EndsWith(".tar.xz", StringComparison.Ordinal) ||
            file.EndsWith(".txz", StringComparison.Ordinal))
            return Invoke(() => ExtractTar(archivePath, destination, 4), "TAR.XZ extraction");

        var extension = Path.GetExtension(file);
        return extension switch
        {
            ".zip" => Invoke(() => ExtractZip(archivePath, destination), "ZIP extraction"),
            ".7z" => Invoke(() => Extract7z(archivePath, destination), "7Z extraction"),
            ".tar" => Invoke(() => ExtractTar(archivePath, destination, 0), "TAR extraction"),
            ".gz" => Invoke(() => ExtractGzipFile(archivePath, destination), "GZIP extraction"),
            ".bz2" => Invoke(() => ExtractBzip2File(archivePath, destination), "BZIP2 extraction"),
            ".xz" => Invoke(() => ExtractXzFile(archivePath, destination), "XZ extraction"),
            ".zst" => Invoke(() => ExtractZstdFile(archivePath, destination), "Zstandard extraction"),
            ".cab" => Invoke(() => ExtractCab(archivePath, destination), "CAB extraction"),
            ".iso" => Invoke(() => ExtractIso(archivePath, destination), "ISO extraction"),
            _ => false
        };
    }

    public static bool TryCreateArchive(
        IReadOnlyList<string> sourcePaths,
        string outputPath,
        bool sevenZip,
        string? baseDirectory)
    {
        if (sourcePaths.Count == 0) return false;
        return Invoke(
            () => sevenZip
                ? Create7z(sourcePaths.ToArray(), (nuint)sourcePaths.Count, outputPath, baseDirectory)
                : CreateZip(sourcePaths.ToArray(), (nuint)sourcePaths.Count, outputPath, baseDirectory),
            sevenZip ? "7Z creation" : "ZIP creation",
            compatibilityFallback: false);
    }

    public static bool TryCreateTarArchive(
        IReadOnlyList<string> sourcePaths,
        string outputPath,
        int compression,
        string? baseDirectory)
    {
        if (sourcePaths.Count == 0) return false;
        if (compression is < 0 or > 4) throw new ArgumentOutOfRangeException(nameof(compression));
        return Invoke(
            () => CreateTar(sourcePaths.ToArray(), (nuint)sourcePaths.Count, outputPath, baseDirectory, (uint)compression),
            compression switch
            {
                0 => "TAR creation",
                1 => "TAR.GZ creation",
                2 => "TAR.ZST creation",
                3 => "TAR.BZ2 creation",
                _ => "TAR.XZ creation"
            },
            compatibilityFallback: false);
    }

    public static bool TryCreateZstdFile(string inputPath, string outputPath, int level = 3)
    {
        return Invoke(() => CreateZstdFile(inputPath, outputPath, level),
            "Zstandard file compression", compatibilityFallback: false);
    }

    public static bool TryCreateBzip2File(string inputPath, string outputPath, uint level = 6)
    {
        return Invoke(() => CreateBzip2File(inputPath, outputPath, level),
            "BZIP2 file compression", compatibilityFallback: false);
    }

    public static bool TryCreateXzFile(string inputPath, string outputPath, uint level = 6)
    {
        return Invoke(() => CreateXzFile(inputPath, outputPath, level),
            "XZ file compression", compatibilityFallback: false);
    }

    public static bool TryCreateRecoveryFile(string archivePath, string recoveryPath)
    {
        return Invoke(() => CreateRecoveryFile(archivePath, recoveryPath),
            "Recovery file creation", compatibilityFallback: false);
    }

    public static bool TryRepairArchive(string archivePath, string recoveryPath, string outputPath)
    {
        return Invoke(() => RepairArchive(archivePath, recoveryPath, outputPath),
            "Archive repair", compatibilityFallback: false);
    }

    public static uint SplitArchive(string archivePath, ulong volumeSize)
    {
        uint count = 0;
        var result = Call(() => SplitArchive(archivePath, volumeSize, out count));
        if (result is null)
            throw new DllNotFoundException("The NZip native archive engine is not installed.");
        EnsureSuccess(result.Value, "Archive splitting", compatibilityFallback: false);
        return count;
    }

    public static bool TryJoinArchiveVolumes(string firstVolumePath, string outputPath)
    {
        return Invoke(() => JoinArchiveVolumes(firstVolumePath, outputPath),
            "Archive volume joining", compatibilityFallback: false);
    }

    public static bool TryVerifyArchive(string archivePath)
    {
        return Path.GetExtension(archivePath).ToLowerInvariant() switch
        {
            ".zip" => Invoke(() => VerifyZip(archivePath), "ZIP integrity test"),
            ".7z" => Invoke(() => Verify7z(archivePath), "7Z integrity test"),
            _ => false
        };
    }

    public static string GetSha256(string filePath)
    {
        var buffer = new byte[65];
        var result = Call(() => Sha256File(filePath, buffer, (nuint)buffer.Length));
        if (result is null)
            throw new DllNotFoundException("The NZip native archive engine is not installed.");
        EnsureSuccess(result.Value, "SHA-256 calculation", compatibilityFallback: false);
        return Encoding.ASCII.GetString(buffer, 0, 64);
    }

    public static bool VerifySha256Hash(string filePath, string expectedHex)
    {
        var result = Call(() => VerifySha256(filePath, expectedHex));
        if (result is null)
            throw new DllNotFoundException("The NZip native archive engine is not installed.");
        EnsureSuccess(result.Value, "SHA-256 verification", compatibilityFallback: false);
        return true;
    }

    private static bool Invoke(Func<int> action, string operation, bool compatibilityFallback = true)
    {
        var result = Call(action);
        if (result is null) return false;
        if (result == Success) return true;
        if (compatibilityFallback && result == CompatibilityFallback) return false;
        EnsureSuccess(result.Value, operation, compatibilityFallback);
        return false;
    }

    private static int? Call(Func<int> action)
    {
        try
        {
            return action();
        }
        catch (DllNotFoundException) { return null; }
        catch (EntryPointNotFoundException) { return null; }
        catch (BadImageFormatException) { return null; }
        catch (MarshalDirectiveException) { return null; }
    }

    private static void EnsureSuccess(int result, string operation, bool compatibilityFallback)
    {
        if (result == Success) return;
        if (compatibilityFallback && result == CompatibilityFallback)
            throw new InvalidOperationException($"{operation} needs the compatibility archive engine.");

        var detail = Marshal.PtrToStringUTF8(LastErrorMessage());
        throw new InvalidDataException(
            string.IsNullOrWhiteSpace(detail)
                ? $"Native {operation} failed."
                : $"Native {operation} failed: {detail}");
    }
}
#endif
