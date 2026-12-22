#if WINDOWS
using System.Runtime.InteropServices;

namespace NZip.Native.Services;

/// <summary>
/// Windows ZIP adapter backed by the Rust native engine. Encrypted ZIPs are
/// deliberately handed to SharpCompress until the Rust AES path is audited.
/// </summary>
internal static class NativeArchiveEngine
{
    private const int Success = 0;
    private const int Error = 1;
    private const int EncryptedCompatibilityFallback = 2;

    [DllImport("nzip_engine", EntryPoint = "nzip_extract_zip", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ExtractZip(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string archivePath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string destination);

    [DllImport("nzip_engine", EntryPoint = "nzip_last_error_message", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr LastErrorMessage();

    public static bool TryExtractZip(string archivePath, string destination)
    {
        int result;
        try
        {
            result = ExtractZip(archivePath, destination);
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
        catch (BadImageFormatException)
        {
            return false;
        }

        if (result == Success)
            return true;

        if (result == EncryptedCompatibilityFallback)
            return false;

        var detail = Marshal.PtrToStringUTF8(LastErrorMessage());
        throw new InvalidDataException(
            string.IsNullOrWhiteSpace(detail)
                ? "The native ZIP engine rejected this archive."
                : $"Native ZIP extraction failed: {detail}");
    }
}
#endif
