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

        var extension = Path.GetExtension(file);
        return extension switch
        {
            ".zip" => Invoke(() => ExtractZip(archivePath, destination), "ZIP extraction"),
            ".7z" => Invoke(() => Extract7z(archivePath, destination), "7Z extraction"),
            ".tar" => Invoke(() => ExtractTar(archivePath, destination, 0), "TAR extraction"),
            ".gz" => Invoke(() => ExtractGzipFile(archivePath, destination), "GZIP extraction"),
            ".zst" => Invoke(() => ExtractZstdFile(archivePath, destination), "Zstandard extraction"),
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
        if (compression is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(compression));
        return Invoke(
            () => CreateTar(sourcePaths.ToArray(), (nuint)sourcePaths.Count, outputPath, baseDirectory, (uint)compression),
            compression switch { 0 => "TAR creation", 1 => "TAR.GZ creation", _ => "TAR.ZST creation" },
            compatibilityFallback: false);
    }

    public static bool TryCreateZstdFile(string inputPath, string outputPath, int level = 3)
    {
        return Invoke(() => CreateZstdFile(inputPath, outputPath, level),
            "Zstandard file compression", compatibilityFallback: false);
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
        EnsureSuccess(result, "SHA-256 calculation", compatibilityFallback: false);
        return Encoding.ASCII.GetString(buffer, 0, 64);
    }

    public static bool VerifySha256Hash(string filePath, string expectedHex)
    {
        var result = Call(() => VerifySha256(filePath, expectedHex));
        EnsureSuccess(result, "SHA-256 verification", compatibilityFallback: false);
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
