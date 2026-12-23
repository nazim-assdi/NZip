#if WINDOWS
using System.Runtime.InteropServices;
using System.Text;

namespace NZip.Native.Services;

/// <summary>
/// Reads the file-type and default application registered with the Windows Shell.
/// This does not maintain a second NZip-only association database: it asks the
/// same Windows association service used by Explorer.
/// </summary>
internal sealed record WindowsFileAssociation(
    string Extension,
    string FileType,
    string? DefaultApplication,
    string? ExecutablePath)
{
    public bool HasDefaultApplication =>
        !string.IsNullOrWhiteSpace(DefaultApplication) ||
        !string.IsNullOrWhiteSpace(ExecutablePath);
}

internal static class WindowsFileAssociationService
{
    private const uint AssocStrExecutable = 2;
    private const uint AssocStrFriendlyDocumentName = 3;
    private const uint AssocStrFriendlyApplicationName = 4;
    private const int S_OK = 0;
    private const int S_FALSE = 1;

    public static WindowsFileAssociation Inspect(string filePath)
    {
        var extension = Path.GetExtension(filePath);
        if (string.IsNullOrWhiteSpace(extension))
            extension = "(no extension)";

        var queryExtension = extension.StartsWith(".", StringComparison.Ordinal)
            ? extension
            : "." + extension;

        var fileType = Query(AssocStrFriendlyDocumentName, queryExtension)
            ?? (queryExtension == "(no extension)"
                ? "Unknown file type"
                : $"{queryExtension.TrimStart('.').ToUpperInvariant()} file");

        var executable = Query(AssocStrExecutable, queryExtension);
        var application = Query(AssocStrFriendlyApplicationName, queryExtension);
        if (string.IsNullOrWhiteSpace(application) && !string.IsNullOrWhiteSpace(executable))
            application = Path.GetFileNameWithoutExtension(executable);

        return new WindowsFileAssociation(
            queryExtension,
            fileType,
            application,
            executable);
    }

    private static string? Query(uint associationString, string extension)
    {
        uint length = 0;
        var result = AssocQueryString(
            0, associationString, extension, null, null, ref length);

        if ((result != S_FALSE && result != S_OK) || length == 0)
            return null;

        var buffer = new StringBuilder(checked((int)length));
        result = AssocQueryString(
            0, associationString, extension, null, buffer, ref length);

        if (result != S_OK)
            return null;

        var value = buffer.ToString().Trim();
        return value.Length == 0 ? null : value;
    }

    [DllImport("Shlwapi.dll", CharSet = CharSet.Unicode, EntryPoint = "AssocQueryStringW",
        ExactSpelling = true)]
    private static extern int AssocQueryString(
        uint flags,
        uint associationString,
        string association,
        string? extra,
        StringBuilder? output,
        ref uint outputLength);
}
#endif
