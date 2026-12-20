using System.Globalization;

namespace NZip.Native.Models;

public sealed class ArchiveItem
{
    public string Key { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string RelativePath { get; init; } = string.Empty;
    public string TypeText { get; init; } = string.Empty;
    public string Icon { get; init; } = "📄";
    public long Size { get; init; }
    public long CompressedSize { get; init; }
    public bool IsDirectory { get; init; }
    public bool IsEncrypted { get; init; }
    public DateTime? Modified { get; init; }
    public string SizeText => IsDirectory ? "—" : FormatSize(Size);
    public string MetaText => IsDirectory ? $"Folder · {RelativePath}" : $"{SizeText} · {TypeText}{(IsEncrypted ? " · Locked" : string.Empty)}";

    public static string FormatSize(long bytes)
    {
        if (bytes < 0) return "—";
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var index = 0;
        while (value >= 1024 && index < units.Length - 1) { value /= 1024; index++; }
        return $"{value.ToString(index == 0 ? "0" : "0.##", CultureInfo.InvariantCulture)} {units[index]}";
    }

    public static string GetIcon(string path, bool directory)
    {
        if (directory) return "📁";
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".zip" or ".rar" or ".7z" or ".tar" or ".gz" or ".tgz" or ".bz2" or ".xz" => "🗜",
            ".pdf" or ".doc" or ".docx" or ".txt" or ".rtf" => "📄",
            ".xls" or ".xlsx" or ".csv" => "📊",
            ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp" => "🖼",
            ".mp3" or ".wav" or ".flac" or ".mp4" or ".mkv" or ".mov" => "🎞",
            ".exe" or ".msi" or ".apk" or ".dll" => "⚙",
            ".cs" or ".js" or ".ts" or ".py" or ".json" or ".xml" or ".html" or ".css" => "⌘",
            _ => "📄"
        };
    }
}
