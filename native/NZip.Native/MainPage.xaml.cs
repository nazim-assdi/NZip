using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using CommunityToolkit.Maui.Storage;
using NZip.Native.Models;
using NZip.Native.Services;

namespace NZip.Native;

public partial class MainPage : ContentPage
{
    private readonly ArchiveService _archiveService;
    private readonly ObservableCollection<ArchiveItem> _visibleItems = [];
    private List<ArchiveItem> _allItems = [];
    private string? _archivePath;
    private string? _archivePassword;
    private string? _lastExternalArchivePath;
    private string _archiveDisplayName = string.Empty;
    private string _currentFolderPrefix = string.Empty;
    private readonly Stack<ArchiveState> _archiveHistory = new();
    private bool _busy;

    private sealed record ArchiveState(
        string ArchivePath,
        string? Password,
        List<ArchiveItem> Items,
        string DisplayName,
        string CurrentFolderPrefix,
        string FormatLabel,
        string SummaryLabel);

    public MainPage(ArchiveService archiveService)
    {
        InitializeComponent();
        _archiveService = archiveService;
        EntriesView.ItemsSource = _visibleItems;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
#if WINDOWS
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        var folderCommand = Array.FindIndex(args, item =>
            string.Equals(item, "--compress-folder", StringComparison.OrdinalIgnoreCase));
        if (folderCommand >= 0 && folderCommand + 1 < args.Length)
        {
            var folderPath = args[folderCommand + 1];
            if (Directory.Exists(folderPath))
            {
                var formatIndex = Array.FindIndex(args, item =>
                    string.Equals(item, "--format", StringComparison.OrdinalIgnoreCase));
                var sevenZip = formatIndex >= 0 && formatIndex + 1 < args.Length &&
                    string.Equals(args[formatIndex + 1], "7z", StringComparison.OrdinalIgnoreCase);
                var locked = args.Any(item => string.Equals(item, "--lock", StringComparison.OrdinalIgnoreCase));
                await CreateFromFolderPathAsync(folderPath, sevenZip, locked);
                return;
            }
        }

        var fileCommand = Array.FindIndex(args, item =>
            string.Equals(item, "--compress-file", StringComparison.OrdinalIgnoreCase));
        if (fileCommand >= 0 && fileCommand + 1 < args.Length)
        {
            var filePath = args[fileCommand + 1];
            if (File.Exists(filePath))
            {
                var fileFormatIndex = Array.FindIndex(args, item =>
                    string.Equals(item, "--format", StringComparison.OrdinalIgnoreCase));
                var fileSevenZip = fileFormatIndex >= 0 && fileFormatIndex + 1 < args.Length &&
                    string.Equals(args[fileFormatIndex + 1], "7z", StringComparison.OrdinalIgnoreCase);
                var fileLocked = args.Any(item =>
                    string.Equals(item, "--lock", StringComparison.OrdinalIgnoreCase));
                await CreateFromFilePathAsync(filePath, fileSevenZip, fileLocked);
                return;
            }
        }

        var openArchiveCommand = Array.FindIndex(args, item =>
            string.Equals(item, "--open-archive", StringComparison.OrdinalIgnoreCase));
        if (openArchiveCommand >= 0 && openArchiveCommand + 1 < args.Length)
        {
            var archivePath = args[openArchiveCommand + 1];
            if (File.Exists(archivePath))
                await OpenArchivePathAsync(archivePath, Path.GetFileName(archivePath));
            return;
        }

        var extractHereCommand = Array.FindIndex(args, item =>
            string.Equals(item, "--extract-here", StringComparison.OrdinalIgnoreCase));
        if (extractHereCommand >= 0 && extractHereCommand + 1 < args.Length)
        {
            await ExtractArchiveFromExplorerAsync(args[extractHereCommand + 1], intoArchiveFolder: false);
            return;
        }

        var extractToFolderCommand = Array.FindIndex(args, item =>
            string.Equals(item, "--extract-to-folder", StringComparison.OrdinalIgnoreCase));
        if (extractToFolderCommand >= 0 && extractToFolderCommand + 1 < args.Length)
        {
            await ExtractArchiveFromExplorerAsync(args[extractToFolderCommand + 1], intoArchiveFolder: true);
            return;
        }

        var externalPath = args.FirstOrDefault(File.Exists);
        if (!string.IsNullOrWhiteSpace(externalPath) &&
            !string.Equals(externalPath, _lastExternalArchivePath, StringComparison.OrdinalIgnoreCase))
        {
            _lastExternalArchivePath = externalPath;
            await OpenAnyLocalFileAsync(externalPath, Path.GetFileName(externalPath));
        }
#endif
#if ANDROID
        var pendingUri = MainActivity.TakePendingArchiveUri();
        if (pendingUri is not null) await OpenArchiveUriAsync(pendingUri);
#endif
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0 || RootGrid is null) return;

        var compact = width < 560;
        RootGrid.Padding = compact
            ? new Thickness(8, 6, 8, 6)
            : new Thickness(8, 5, 8, 5);
        RootGrid.RowSpacing = compact ? 6 : 5;
        HeaderPanel.Padding = compact
            ? new Thickness(7, 5)
            : new Thickness(9, 4);
        LogoImage.WidthRequest = compact ? 30 : 34;
        LogoImage.HeightRequest = compact ? 30 : 34;
        HeaderTagline.IsVisible = width >= 390;
        foreach (var button in ActionsPanel.Children.OfType<Button>())
        {
            button.WidthRequest = compact ? Math.Max(124, (width - 32) / 2) : 68;
            button.HeightRequest = compact ? 42 : 44;
            button.FontSize = compact ? 10 : 9;
            button.Padding = compact ? new Thickness(6, 5) : new Thickness(2, 2);
        }
    }

    private async Task ExtractStandaloneArchiveAsync(string archivePath, string displayName)
    {
#if WINDOWS
        try
        {
            if (Path.GetExtension(archivePath).Equals(".iso", StringComparison.OrdinalIgnoreCase))
            {
                var isoAction = await DisplayActionSheet("ISO image", "Cancel", null,
                    "Extract ISO contents", "Mount ISO in Windows");
                if (isoAction == "Mount ISO in Windows")
                {
                    await MountIsoImageAsync(archivePath);
                    return;
                }
                if (isoAction != "Extract ISO contents") return;
            }

            var destination = await FolderPicker.Default.PickAsync();
            if (!destination.IsSuccessful) return;
            SetBusy(true, $"Extracting {displayName}…");
            var progress = CreateProgress();
            await Task.Run(() => _archiveService.Extract(archivePath, destination.Folder.Path, null,
                null, (percent, label) => progress.Report((percent, label))));
            SetBusy(false, $"{displayName} extracted.");
            await DisplayAlert("Extraction complete", $"Saved to:{Environment.NewLine}{destination.Folder.Path}", "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Native extraction failed.");
            await DisplayAlert("NZip", ex.Message, "Close");
        }
#else
        await DisplayAlert("NZip", "ISO and CAB extraction is currently available in the Windows version.", "Close");
#endif
    }

    private async Task MountIsoImageAsync(string imagePath)
    {
#if WINDOWS
        try
        {
            var escaped = imagePath.Replace("'", "''");
            var command = $"Mount-DiskImage -ImagePath '{escaped}'";
            var start = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"{command}\"",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Normal
            };
            SetBusy(true, "Mounting ISO image…");
            using var process = Process.Start(start)
                ?? throw new InvalidOperationException("Windows could not start the ISO mounting command.");
            await Task.Run(process.WaitForExit);
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Windows ISO mount failed with exit code {process.ExitCode}.");
            SetBusy(false, "ISO mounted in Windows.");
            await DisplayAlert("ISO mounted", "The ISO image is now available as a virtual drive in File Explorer.", "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "ISO mount failed.");
            await DisplayAlert("NZip", ex.Message, "Close");
        }
#endif
    }

    private async Task ExtractWimImageAsync(string imagePath)
    {
#if WINDOWS
        try
        {
            var indexText = await DisplayPromptAsync("Apply WIM image",
                "Enter the image index to apply. Use DISM /Get-WimInfo to view available indexes.",
                "Continue", "Cancel", initialValue: "1", keyboard: Keyboard.Numeric);
            if (!int.TryParse(indexText, out var imageIndex) || imageIndex < 1) return;

            var destination = await FolderPicker.Default.PickAsync();
            if (!destination.IsSuccessful) return;

            if (!await DisplayAlert("Windows image deployment",
                "Windows DISM will request administrator permission and apply this WIM image into the selected folder. Existing files may be replaced.",
                "Continue", "Cancel")) return;

            SetBusy(true, "Applying WIM image with DISM…");
            var info = new ProcessStartInfo
            {
                FileName = "dism.exe",
                Arguments = $"/Apply-Image /ImageFile:\"{imagePath}\" /Index:{imageIndex} /ApplyDir:\"{destination.Folder.Path}\" /CheckIntegrity",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Normal
            };
            using var process = Process.Start(info)
                ?? throw new InvalidOperationException("Windows DISM could not be started.");
            await Task.Run(process.WaitForExit);
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"DISM failed with exit code {process.ExitCode}.");

            SetBusy(false, "WIM image applied.");
            await DisplayAlert("WIM extraction complete",
                $"Image {imageIndex} was applied to:{Environment.NewLine}{destination.Folder.Path}", "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "WIM image deployment failed.");
            await DisplayAlert("WIM", ex.Message, "Close");
        }
#else
        await DisplayAlert("WIM", "WIM image deployment is available only on Windows.", "Close");
#endif
    }

    private async void OnAdvancedClicked(object sender, EventArgs e)
    {
#if WINDOWS
        if (_busy) return;
        if (string.IsNullOrWhiteSpace(_archivePath) || !File.Exists(_archivePath))
        {
            await DisplayAlert("NZip", "Open an archive first.", "Close");
            return;
        }

        var action = await DisplayActionSheet("Advanced archive tools", "Cancel", null,
            "Split archive into volumes",
            "Create recovery file",
            "Repair using recovery file",
            "Join volume set");
        switch (action)
        {
            case "Create recovery file":
                await CreateRecoveryFileAsync();
                break;
            case "Split archive into volumes":
                await SplitCurrentArchiveAsync();
                break;
            case "Repair using recovery file":
                await RepairCurrentArchiveAsync();
                break;
            case "Join volume set":
                await JoinVolumeSetAsync();
                break;
        }
#else
        await DisplayAlert("NZip", "Advanced native archive tools are available in the Windows version.", "Close");
#endif
    }

    private async Task CreateRecoveryFileAsync()
    {
        if (string.IsNullOrWhiteSpace(_archivePath)) return;
        try
        {
            var folder = await FolderPicker.Default.PickAsync();
            if (!folder.IsSuccessful) return;
            var archiveCopy = Path.Combine(folder.Folder.Path, Path.GetFileName(_archivePath));
            if (!string.Equals(Path.GetFullPath(_archivePath), Path.GetFullPath(archiveCopy), StringComparison.OrdinalIgnoreCase))
                File.Copy(_archivePath, archiveCopy, overwrite: false);
            var recoveryPath = archiveCopy + ".nziprec";
            SetBusy(true, "Building Reed-Solomon recovery record…");
            await Task.Run(() => _archiveService.CreateRecoveryFile(archiveCopy, recoveryPath));
            SetBusy(false, "Recovery record created.");
            await DisplayAlert("NZip recovery", $"Recovery file saved to:{Environment.NewLine}{recoveryPath}", "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Recovery record failed.");
            await DisplayAlert("NZip", ex.Message, "Close");
        }
    }

    private async Task SplitCurrentArchiveAsync()
    {
        if (string.IsNullOrWhiteSpace(_archivePath)) return;
        var sizeChoice = await DisplayActionSheet("Volume size", "Cancel", null, "100 MB", "700 MB", "4 GB");
        ulong bytes = sizeChoice switch
        {
            "100 MB" => 100UL * 1024 * 1024,
            "700 MB" => 700UL * 1024 * 1024,
            "4 GB" => 4UL * 1024 * 1024 * 1024,
            _ => 0
        };
        if (bytes == 0) return;

        try
        {
            var folder = await FolderPicker.Default.PickAsync();
            if (!folder.IsSuccessful) return;
            var archiveCopy = Path.Combine(folder.Folder.Path, Path.GetFileName(_archivePath));
            if (!string.Equals(Path.GetFullPath(_archivePath), Path.GetFullPath(archiveCopy), StringComparison.OrdinalIgnoreCase))
                File.Copy(_archivePath, archiveCopy, overwrite: false);
            SetBusy(true, "Splitting archive into volumes…");
            var count = await Task.Run(() => _archiveService.SplitArchive(archiveCopy, bytes));
            SetBusy(false, $"Created {count} volume parts.");
            await DisplayAlert("NZip volumes",
                $"{count} parts and a .nzipvol manifest were saved beside the archive. The original archive was kept.",
                "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Archive splitting failed.");
            await DisplayAlert("NZip", ex.Message, "Close");
        }
    }

    private async Task RepairCurrentArchiveAsync()
    {
        if (string.IsNullOrWhiteSpace(_archivePath)) return;
        try
        {
            var recovery = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Select the matching .nziprec recovery file"
            });
            if (recovery is null) return;
            var recoveryPath = await CopyPickedFileToCacheAsync(recovery);
            var folder = await FolderPicker.Default.PickAsync();
            if (!folder.IsSuccessful) return;
            var output = Path.Combine(folder.Folder.Path, Path.GetFileName(_archivePath) + ".repaired");
            if (!await DisplayAlert("Repair archive",
                $"Repair into a new file? The damaged original will remain unchanged.{Environment.NewLine}{output}",
                "Repair", "Cancel")) return;

            SetBusy(true, "Reconstructing damaged archive blocks…");
            await Task.Run(() => _archiveService.RepairArchive(_archivePath, recoveryPath, output));
            SetBusy(false, "Archive repaired.");
            await DisplayAlert("Repair complete", $"Repaired copy saved to:{Environment.NewLine}{output}", "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Archive repair failed.");
            await DisplayAlert("NZip", ex.Message, "Close");
        }
    }

    private async Task JoinVolumeSetAsync()
    {
        try
        {
            var first = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Select first .001 volume part" });
            if (first is null) return;
            var firstPath = first.FullPath;
            if (string.IsNullOrWhiteSpace(firstPath) || !File.Exists(firstPath))
                throw new FileNotFoundException("The selected volume must be a local file.");
            if (!first.FileName.EndsWith(".001", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Select the first volume part ending in .001.");

            var folder = await FolderPicker.Default.PickAsync();
            if (!folder.IsSuccessful) return;
            var outputName = Path.GetFileNameWithoutExtension(first.FileName);
            var output = Path.Combine(folder.Folder.Path, outputName);
            SetBusy(true, "Joining archive volumes and verifying SHA-256…");
            await Task.Run(() => _archiveService.JoinArchiveVolumes(firstPath, output));
            SetBusy(false, "Archive volume set joined.");
            await DisplayAlert("NZip", $"Joined archive saved to:{Environment.NewLine}{output}", "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Could not join volume set.");
            await DisplayAlert("NZip", ex.Message, "Close");
        }
    }

    private async Task OpenArchivePathAsync(string localPath, string displayName, bool isNestedArchive = false)
    {
        if (_busy || !File.Exists(localPath)) return;
        var extension = Path.GetExtension(localPath);
        if (extension.Equals(".wim", StringComparison.OrdinalIgnoreCase))
        {
            await ExtractWimImageAsync(localPath);
            return;
        }
        if (extension.Equals(".iso", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".cab", StringComparison.OrdinalIgnoreCase))
        {
            await ExtractStandaloneArchiveAsync(localPath, displayName);
            return;
        }
        try
        {
            SetBusy(true, $"Opening {displayName}…");
            string? password = null;
            try
            {
                LoadArchive(localPath, null);
            }
            catch (Exception firstError) when (LooksLikePasswordProblem(firstError))
            {
                SetBusy(false, "Password required.");
                password = await PromptPasswordAsync("Unlock archive",
                    "Enter the password. It is used only on this device.");
                if (string.IsNullOrEmpty(password))
                {
                    SetBusy(false, "Password entry cancelled.");
                    return;
                }
                SetBusy(true, "Unlocking archive…");
                LoadArchive(localPath, password);
            }

            if (password is null && _allItems.Any(item => item.IsEncrypted))
            {
                SetBusy(false, "Password required for encrypted files.");
                password = await PromptPasswordAsync("Unlock encrypted files",
                    "This archive shows its file names, but its contents are encrypted.");
                if (!string.IsNullOrEmpty(password))
                {
                    SetBusy(true, "Unlocking encrypted entries…");
                    LoadArchive(localPath, password);
                }
            }

            if (!isNestedArchive) _archiveHistory.Clear();
            _archivePath = localPath;
            _archivePassword = password;
            _archiveDisplayName = displayName;
            _currentFolderPrefix = string.Empty;
            ArchiveFormatLabel.Text = GetFormat(displayName);
            ArchiveFormatLabel.TextColor = Color.FromArgb("#C2A17D");
            var files = _allItems.Where(item => !item.IsDirectory).ToList();
            var size = files.Sum(item => item.Size);
            ArchiveSummaryLabel.Text = $"{files.Count} files · {ArchiveItem.FormatSize(size)}";
            EntriesView.SelectedItems.Clear();
            ApplyFilter(string.Empty);
            SetBusy(false, $"Opened {displayName}");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Could not open archive.");
            await DisplayAlert("NZip", ex.Message, "Close");
        }
    }

#if ANDROID
    public async Task OpenArchiveUriAsync(Android.Net.Uri uri)
    {
        try
        {
            var resolver = Android.App.Application.Context.ContentResolver
                ?? throw new InvalidOperationException("Android file access is unavailable.");
            var displayName = uri.LastPathSegment ?? "archive.zip";
            using (var cursor = resolver.Query(uri, null, null, null, null))
            {
                if (cursor is not null && cursor.MoveToFirst())
                {
                    var column = cursor.GetColumnIndex(Android.Provider.IOpenableColumns.DisplayName);
                    if (column >= 0) displayName = cursor.GetString(column) ?? displayName;
                }
            }

            displayName = Path.GetFileName(displayName);
            var localPath = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}_{displayName}");
            await using (var input = resolver.OpenInputStream(uri)
                ?? throw new InvalidOperationException("Could not read the selected archive."))
            await using (var output = File.Create(localPath))
                await input.CopyToAsync(output);

            await OpenArchivePathAsync(localPath, displayName);
        }
        catch (Exception ex)
        {
            SetBusy(false, "Could not open the selected file.");
            await DisplayAlert("NZip", ex.Message, "Close");
        }
    }
#endif

    private async void OnOpenClicked(object sender, EventArgs e)
    {
        if (_busy) return;
        try
        {
            var picked = await FilePicker.Default.PickAsync(
                new PickOptions { PickerTitle = "Open an archive or file" });
            if (picked is null) return;

            string localPath;
#if WINDOWS
            localPath = File.Exists(picked.FullPath)
                ? picked.FullPath
                : await CopyPickedFileToCacheAsync(picked);
#else
            localPath = await CopyPickedFileToCacheAsync(picked);
#endif
            await OpenAnyLocalFileAsync(localPath, Path.GetFileName(picked.FileName));
        }
        catch (Exception ex)
        {
            SetBusy(false, "Could not open the selected file.");
            await DisplayAlert("NZip", ex.Message, "Close");
        }
    }

    private static bool IsArchiveFileName(string fileName) =>
        IsArchiveEntry(new ArchiveItem { Name = Path.GetFileName(fileName) });

    private static ArchiveItem CreateLocalFileItem(string path, string displayName)
    {
        var name = Path.GetFileName(displayName);
        var info = new FileInfo(path);
        var extension = Path.GetExtension(name).TrimStart('.');
        return new ArchiveItem
        {
            Key = name,
            Name = name,
            RelativePath = name,
            TypeText = extension.Length == 0 ? "File" : extension.ToUpperInvariant(),
            Size = info.Exists ? info.Length : 0,
            Modified = info.Exists ? info.LastWriteTime : null,
            Icon = ArchiveItem.GetIcon(name, directory: false)
        };
    }

    private async Task OpenAnyLocalFileAsync(string path, string displayName)
    {
        if (!File.Exists(path)) return;
        if (IsArchiveFileName(displayName))
        {
            await OpenArchivePathAsync(path, displayName);
            return;
        }

        var item = CreateLocalFileItem(path, displayName);
        if (!await ConfirmExternalOpenAsync(item)) return;
        try
        {
            await LaunchLocalFileAsync(item, path);
        }
        catch (Exception ex)
        {
            SetBusy(false, $"No installed app could open {item.Name}.");
            await DisplayAlert("Open file",
                $"The system could not find a compatible app for {item.Name}.\n\n{ex.Message}",
                "Close");
        }
    }

    private async Task<string> CopyPickedFileToCacheAsync(FileResult picked)
    {
        var name = Path.GetFileName(picked.FileName);
        var target = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}_{name}");
        await using var source = await picked.OpenReadAsync();
        await using var destination = File.Create(target);
        await source.CopyToAsync(destination);
        return target;
    }

    private void LoadArchive(string path, string? password)
    {
        _allItems = _archiveService.ListEntries(path, password).ToList();
        ApplyFilter(SearchEntry.Text);
    }

    private async void OnExtractClicked(object sender, EventArgs e)
    {
        if (_busy || string.IsNullOrWhiteSpace(_archivePath))
        {
            await DisplayAlert("NZip", "Open an archive first.", "Close");
            return;
        }

        var selected = EntriesView.SelectedItems.OfType<ArchiveItem>()
            .Select(item => item.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (selected.Length == 0 &&
            !await DisplayAlert("Extract all", "Nothing is selected. Extract the entire archive?",
                "Extract all", "Cancel"))
            return;

        await ExtractToPickedFolderAsync(selected.Length == 0 ? null : selected,
            selected.Length == 0 ? "Extracting archive…" : "Extracting selected items…");
    }

    private async Task ExtractToPickedFolderAsync(IReadOnlyCollection<string>? selected, string status)
    {
        if (string.IsNullOrWhiteSpace(_archivePath) || _busy) return;
        try
        {
            var folder = await FolderPicker.Default.PickAsync();
            if (!folder.IsSuccessful)
            {
                if (folder.Exception is not null)
                    await DisplayAlert("Folder selection", folder.Exception.Message, "Close");
                return;
            }

            if (!await RunExtractionAsync(_archivePath, folder.Folder.Path, selected, status)) return;
            await DisplayAlert("Extraction complete",
                $"Files extracted to:{Environment.NewLine}{folder.Folder.Path}", "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Extraction failed.");
            await DisplayAlert("Extraction error", ex.Message, "Close");
        }
    }

    private async Task ExtractToPathAsync(IReadOnlyCollection<string> selected, string destination, string status)
    {
        if (string.IsNullOrWhiteSpace(_archivePath) || _busy) return;
        try
        {
            if (!await RunExtractionAsync(_archivePath, destination, selected, status)) return;
            await DisplayAlert("Extraction complete", $"Files extracted to:{Environment.NewLine}{destination}", "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Extraction failed.");
            await DisplayAlert("Extraction error", ex.Message, "Close");
        }
    }

    private async Task<bool> RunExtractionAsync(string archivePath, string destination,
        IReadOnlyCollection<string>? selected, string status)
    {
        if (!await EnsurePasswordForEntriesAsync(selected)) return false;
        SetBusy(true, status);
        var progress = CreateProgress();
        await Task.Run(() => _archiveService.Extract(archivePath, destination, selected,
            _archivePassword, (percent, label) => progress.Report((percent, label))));
        SetBusy(false, "Extraction completed.");
        return true;
    }

    private async Task<bool> EnsurePasswordForEntriesAsync(IReadOnlyCollection<string>? selected)
    {
        if (!string.IsNullOrEmpty(_archivePassword)) return true;
        var needsPassword = _allItems.Any(item =>
            item.IsEncrypted &&
            (selected is null || selected.Count == 0 ||
             selected.Any(key =>
             {
                 var normalized = key.Replace('\\', '/').TrimStart('/');
                 var entry = item.Key.Replace('\\', '/').TrimStart('/');
                 return string.Equals(normalized, entry, StringComparison.OrdinalIgnoreCase) ||
                        entry.StartsWith(normalized.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);
             })));

        if (!needsPassword) return true;
        var entered = await PromptPasswordAsync("Unlock encrypted entries",
            "Enter the archive password to read or extract these files.");
        if (string.IsNullOrWhiteSpace(entered)) return false;
        _archivePassword = entered;
        return true;
    }

    private async void OnTestClicked(object sender, EventArgs e)
    {
        if (_busy || string.IsNullOrWhiteSpace(_archivePath))
        {
            await DisplayAlert("NZip", "Open an archive first.", "Close");
            return;
        }
        try
        {
            if (!await EnsurePasswordForEntriesAsync(null)) return;
            SetBusy(true, "Checking archive data and checksums…");
            var progress = CreateProgress();
            await Task.Run(() => _archiveService.Test(_archivePath, _archivePassword,
                (percent, label) => progress.Report((percent, label))));
            SetBusy(false, "Archive test passed.");
            await DisplayAlert("Test complete",
                "Every readable file was decompressed successfully.", "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Archive test failed.");
            await DisplayAlert("Test failed", ex.Message, "Close");
        }
    }

    private async void OnCompressClicked(object sender, EventArgs e)
    {
        if (_busy) return;

        var selectedArchiveItems = EntriesView.SelectedItems.OfType<ArchiveItem>().ToList();
        if (!string.IsNullOrWhiteSpace(_archivePath) && selectedArchiveItems.Count > 0)
        {
            var selectedAction = await DisplayActionSheet("Compress selected entries", "Cancel", null,
                "ZIP", "Locked ZIP · AES-256", "7Z", "Locked 7Z · AES-256");
            var selectedItem = selectedArchiveItems[0];
            switch (selectedAction)
            {
                case "ZIP":
                    await CompressArchiveSelectionAsync(selectedItem, sevenZip: false, locked: false);
                    break;
                case "Locked ZIP · AES-256":
                    await CompressArchiveSelectionAsync(selectedItem, sevenZip: false, locked: true);
                    break;
                case "7Z":
                    await CompressArchiveSelectionAsync(selectedItem, sevenZip: true, locked: false);
                    break;
                case "Locked 7Z · AES-256":
                    await CompressArchiveSelectionAsync(selectedItem, sevenZip: true, locked: true);
                    break;
            }
            return;
        }

#if WINDOWS
        var action = await DisplayActionSheet("Create archive", "Cancel", null,
            "Files → ZIP", "Folder → ZIP", "Files → Locked ZIP",
            "Folder → Locked ZIP", "Files → 7Z", "Folder → 7Z",
            "Files → Locked 7Z", "Folder → Locked 7Z",
            "Files → TAR", "Folder → TAR",
            "Files → TAR.GZ", "Folder → TAR.GZ",
            "Files → TAR.ZST", "Folder → TAR.ZST",
            "Files → TAR.BZ2", "Folder → TAR.BZ2",
            "Files → TAR.XZ", "Folder → TAR.XZ",
            "Files → ZSTD", "Files → BZIP2", "Files → XZ");
#else
        var action = await DisplayActionSheet("Create archive", "Cancel", null,
            "Files → ZIP", "Folder → ZIP", "Files → Locked ZIP",
            "Folder → Locked ZIP", "Files → 7Z", "Folder → 7Z",
            "Files → Locked 7Z", "Folder → Locked 7Z");
#endif
        switch (action)
        {
            case "Files → ZIP":
                await CreateFromFilesAsync(sevenZip: false, locked: false);
                break;
            case "Folder → ZIP":
                await CreateFromFolderAsync(sevenZip: false, locked: false);
                break;
            case "Files → Locked ZIP":
                await CreateFromFilesAsync(sevenZip: false, locked: true);
                break;
            case "Folder → Locked ZIP":
                await CreateFromFolderAsync(sevenZip: false, locked: true);
                break;
            case "Files → 7Z":
                await CreateFromFilesAsync(sevenZip: true, locked: false);
                break;
            case "Folder → 7Z":
                await CreateFromFolderAsync(sevenZip: true, locked: false);
                break;
            case "Files → Locked 7Z":
                await CreateFromFilesAsync(sevenZip: true, locked: true);
                break;
            case "Folder → Locked 7Z":
                await CreateFromFolderAsync(sevenZip: true, locked: true);
                break;
            case "Files → TAR":
                await CreateFromFilesAsync(sevenZip: false, locked: false, archiveFormat: ".tar");
                break;
            case "Folder → TAR":
                await CreateFromFolderAsync(sevenZip: false, locked: false, archiveFormat: ".tar");
                break;
            case "Files → TAR.GZ":
                await CreateFromFilesAsync(sevenZip: false, locked: false, archiveFormat: ".tar.gz");
                break;
            case "Folder → TAR.GZ":
                await CreateFromFolderAsync(sevenZip: false, locked: false, archiveFormat: ".tar.gz");
                break;
            case "Files → TAR.ZST":
                await CreateFromFilesAsync(sevenZip: false, locked: false, archiveFormat: ".tar.zst");
                break;
            case "Folder → TAR.ZST":
                await CreateFromFolderAsync(sevenZip: false, locked: false, archiveFormat: ".tar.zst");
                break;
            case "Files → ZSTD":
                await CreateFromFilesAsync(sevenZip: false, locked: false, archiveFormat: ".zst");
                break;
            case "Files → TAR.BZ2":
                await CreateFromFilesAsync(sevenZip: false, locked: false, archiveFormat: ".tar.bz2");
                break;
            case "Folder → TAR.BZ2":
                await CreateFromFolderAsync(sevenZip: false, locked: false, archiveFormat: ".tar.bz2");
                break;
            case "Files → TAR.XZ":
                await CreateFromFilesAsync(sevenZip: false, locked: false, archiveFormat: ".tar.xz");
                break;
            case "Folder → TAR.XZ":
                await CreateFromFolderAsync(sevenZip: false, locked: false, archiveFormat: ".tar.xz");
                break;
            case "Files → BZIP2":
                await CreateFromFilesAsync(sevenZip: false, locked: false, archiveFormat: ".bz2");
                break;
            case "Files → XZ":
                await CreateFromFilesAsync(sevenZip: false, locked: false, archiveFormat: ".xz");
                break;
        }
    }

    private async Task CreateFromFilesAsync(bool sevenZip, bool locked, string? archiveFormat = null)
    {
        try
        {
            var picked = (await FilePicker.Default.PickMultipleAsync(new PickOptions
            {
                PickerTitle = "Select files to compress"
            }))?.ToList() ?? [];
            if (picked.Count == 0) return;

            var temporaryRoot = Path.Combine(FileSystem.CacheDirectory, $"nzip-create-{Guid.NewGuid():N}");
            Directory.CreateDirectory(temporaryRoot);
            var localPaths = new List<string>();
            try
            {
                foreach (var file in picked)
                {
                    var name = Path.GetFileName(file.FileName);
                    var local = Path.Combine(temporaryRoot, name);
                    await using var input = await file.OpenReadAsync();
                    await using var output = File.Create(local);
                    await input.CopyToAsync(output);
                    localPaths.Add(local);
                }

                var suggested = Path.GetFileNameWithoutExtension(picked[0].FileName);
                await CompressPathsAsync(localPaths, temporaryRoot, sevenZip, locked, suggested, archiveFormat);
            }
            finally
            {
                TryDeleteDirectory(temporaryRoot);
            }
        }
        catch (Exception ex)
        {
            SetBusy(false, "Could not prepare files.");
            await DisplayAlert("Compress", ex.Message, "Close");
        }
    }

    private async Task CreateFromFolderAsync(bool sevenZip, bool locked, string? archiveFormat = null)
    {
        try
        {
            var folder = await FolderPicker.Default.PickAsync();
            if (!folder.IsSuccessful)
            {
                if (folder.Exception is not null)
                    await DisplayAlert("Folder selection", folder.Exception.Message, "Close");
                return;
            }

            await CreateFromFolderPathAsync(folder.Folder.Path, sevenZip, locked, archiveFormat);
        }
        catch (Exception ex)
        {
            SetBusy(false, "Folder compression failed.");
            await DisplayAlert("Compress folder", ex.Message, "Close");
        }
    }

    private async Task CreateFromFolderPathAsync(string sourceFolder, bool sevenZip, bool locked, string? archiveFormat = null)
    {
        try
        {
            var files = Directory.EnumerateFiles(sourceFolder, "*", SearchOption.AllDirectories)
                .Where(path => !IsInsideNZipCache(path))
                .ToList();
            if (files.Count == 0)
            {
                await DisplayAlert("NZip", "The selected folder contains no files.", "Close");
                return;
            }

            await CompressPathsAsync(files, sourceFolder, sevenZip, locked,
                new DirectoryInfo(sourceFolder).Name, archiveFormat);
        }
        catch (Exception ex)
        {
            SetBusy(false, "Folder compression failed.");
            await DisplayAlert("Compress folder", ex.Message, "Close");
        }
    }

    private async Task ExtractArchiveFromExplorerAsync(string archivePath, bool intoArchiveFolder)
    {
        if (_busy || !File.Exists(archivePath)) return;

        try
        {
            archivePath = Path.GetFullPath(archivePath);
            _archivePath = null;
            _archivePassword = null;
            _allItems = [];
            _visibleItems.Clear();

            await OpenArchivePathAsync(archivePath, Path.GetFileName(archivePath));
            if (string.IsNullOrWhiteSpace(_archivePath)) return;

            var parent = Path.GetDirectoryName(archivePath);
            if (string.IsNullOrWhiteSpace(parent))
                throw new InvalidOperationException("The archive location could not be determined.");

            var destination = intoArchiveFolder
                ? Path.Combine(parent, GetArchiveFolderName(archivePath))
                : parent;

            var existingFiles = GetExistingExtractionTargets(destination);
            if (existingFiles.Count > 0 &&
                !await DisplayAlert("Files already exist",
                    $"{existingFiles.Count} file(s) already exist in the extraction location. Replace them?",
                    "Replace", "Cancel"))
            {
                SetBusy(false, "Extraction cancelled.");
                return;
            }

            if (!await RunExtractionAsync(archivePath, destination, null,
                    intoArchiveFolder ? "Extracting to archive folder…" : "Extracting here…"))
                return;

            SetBusy(false, "Extraction completed.");
            await DisplayAlert("Extraction complete",
                $"Extracted to:{Environment.NewLine}{destination}", "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Extraction failed.");
            await DisplayAlert("NZip extraction", ex.Message, "Close");
        }
    }

    private List<string> GetExistingExtractionTargets(string destination)
    {
        var existing = new List<string>();
        var root = Path.GetFullPath(destination);
        var prefix = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;

        foreach (var item in _allItems.Where(item => !item.IsDirectory))
        {
            try
            {
                var relative = item.RelativePath.Replace('/', Path.DirectorySeparatorChar)
                    .Replace('\\', Path.DirectorySeparatorChar);
                var target = Path.GetFullPath(Path.Combine(root, relative));
                if (target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && File.Exists(target))
                    existing.Add(target);
            }
            catch
            {
                // Invalid archive paths are rejected by ArchiveService before writing.
            }
        }

        return existing;
    }

    private static string GetArchiveFolderName(string archivePath)
    {
        var name = Path.GetFileName(archivePath);
        foreach (var extension in new[] { ".tar.gz", ".tar.bz2", ".tar.xz", ".tar.zst", ".tgz", ".tbz", ".tbz2", ".txz", ".tzst", ".zip", ".rar", ".7z", ".tar", ".gz", ".bz2", ".xz", ".zst" })
        {
            if (name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                return name[..^extension.Length];
        }
        return Path.GetFileNameWithoutExtension(name);
    }

    private async Task CreateFromFilePathAsync(string sourceFile, bool sevenZip, bool locked)
    {
        if (!File.Exists(sourceFile)) return;
        try
        {
            var fullPath = Path.GetFullPath(sourceFile);
            var parent = Path.GetDirectoryName(fullPath);
            var suggestedName = Path.GetFileNameWithoutExtension(fullPath);
            await CompressPathsAsync([fullPath], parent, sevenZip, locked, suggestedName);
        }
        catch (Exception ex)
        {
            SetBusy(false, "File compression failed.");
            await DisplayAlert("Compress file", ex.Message, "Close");
        }
    }

    private async Task CompressPathsAsync(IReadOnlyList<string> files, string? baseDirectory,
        bool sevenZip, bool locked, string suggestedName, string? archiveFormat = null)
    {
        if (files.Count == 0) return;
        var extension = archiveFormat ?? (sevenZip ? ".7z" : ".zip");
        var isTar = extension is ".tar" or ".tar.gz" or ".tar.zst" or ".tar.bz2" or ".tar.xz";
        var isZstdFile = extension == ".zst";
        var isBzip2File = extension == ".bz2";
        var isXzFile = extension == ".xz";
        var isSingleFileCompression = isZstdFile || isBzip2File || isXzFile;
        if (locked && (isTar || isSingleFileCompression))
        {
            await DisplayAlert("NZip", "Password protection is currently available for ZIP and 7Z archives only.", "Close");
            return;
        }
        if (isSingleFileCompression && files.Count != 1)
        {
            await DisplayAlert("NZip", "A standalone compressed file (.zst, .bz2 or .xz) accepts one input file at a time.", "Close");
            return;
        }
        string? password = null;
        if (locked)
        {
            var lockMessage = sevenZip
                ? "Choose a password with at least 8 characters. File names and metadata will also be encrypted."
                : "Choose a password with at least 8 characters. ZIP file contents use WinZip AES-256; file names remain visible.";
            password = await PromptPasswordAsync("Lock archive", lockMessage);
            if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
            {
                await DisplayAlert("NZip", "Use a password with at least 8 characters.", "Close");
                return;
            }

            var confirmation = await PromptPasswordAsync("Confirm password", "Enter the same password again.");
            if (!string.Equals(password, confirmation, StringComparison.Ordinal))
            {
                await DisplayAlert("NZip", "The passwords did not match.", "Close");
                return;
            }
        }

        var destination = await FolderPicker.Default.PickAsync();
        if (!destination.IsSuccessful)
        {
            if (destination.Exception is not null)
                await DisplayAlert("Folder selection", destination.Exception.Message, "Close");
            return;
        }

        var defaultName = suggestedName + (locked ? "-locked" : string.Empty) + extension;
        var formatTitle = extension.TrimStart('.').ToUpperInvariant();
        var name = await DisplayPromptAsync($"Create {formatTitle}",
            "Enter the archive name.", "Create", "Cancel", placeholder: defaultName,
            initialValue: defaultName, maxLength: 120, keyboard: Keyboard.Text);
        if (string.IsNullOrWhiteSpace(name)) return;
        name = Path.GetFileName(name.Trim());
        if (!name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) name += extension;
        var outputPath = Path.Combine(destination.Folder.Path, name);
        if (files.Any(file => string.Equals(Path.GetFullPath(file), Path.GetFullPath(outputPath),
                StringComparison.OrdinalIgnoreCase)))
        {
            await DisplayAlert("NZip", "The output archive cannot overwrite one of the source files.", "Close");
            return;
        }

        try
        {
            SetBusy(true, locked
                ? $"Creating AES-256 locked {extension.TrimStart('.').ToUpperInvariant()}…"
                : $"Creating {extension.TrimStart('.').ToUpperInvariant()}…");
            var progress = CreateProgress();
            await Task.Run(() =>
            {
                if (isZstdFile)
                {
                    _archiveService.CreateZstdFile(files[0], outputPath, level: 3);
                }
                else if (isBzip2File)
                {
                    _archiveService.CreateBzip2File(files[0], outputPath, level: 6);
                }
                else if (isXzFile)
                {
                    _archiveService.CreateXzFile(files[0], outputPath, level: 6);
                }
                else if (isTar)
                {
                    var compression = extension switch
                    {
                        ".tar" => 0,
                        ".tar.gz" => 1,
                        ".tar.zst" => 2,
                        ".tar.bz2" => 3,
                        _ => 4
                    };
                    _archiveService.CreateTarArchive(files, outputPath, compression, baseDirectory);
                    progress.Report((100, "TAR archive created"));
                }
                else
                {
                    _archiveService.CreateArchive(files, outputPath, sevenZip,
                        (percent, label) => progress.Report((percent, label)), baseDirectory, password);
                }
            });
            SetBusy(false, $"Created {name}");
            await DisplayAlert("Archive created", $"Saved to:{Environment.NewLine}{outputPath}", "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Archive creation failed.");
            try { if (File.Exists(outputPath)) File.Delete(outputPath); } catch { }
            await DisplayAlert("Compress error", ex.Message, "Close");
        }
    }

    private async Task CompressArchiveSelectionAsync(ArchiveItem contextItem, bool sevenZip, bool locked)
    {
        if (_busy || string.IsNullOrWhiteSpace(_archivePath)) return;
        var keys = GetContextSelection(contextItem);
        var temporaryRoot = Path.Combine(FileSystem.CacheDirectory, $"nzip-selection-{Guid.NewGuid():N}");
        try
        {
            if (!await EnsurePasswordForEntriesAsync(keys)) return;
            Directory.CreateDirectory(temporaryRoot);
            SetBusy(true, "Preparing selected archive entries…");
            var progress = CreateProgress();
            await Task.Run(() => _archiveService.Extract(_archivePath, temporaryRoot, keys,
                _archivePassword, (percent, label) => progress.Report((percent, label))));
            var files = Directory.EnumerateFiles(temporaryRoot, "*", SearchOption.AllDirectories).ToList();
            SetBusy(false, "Selected entries prepared.");
            if (files.Count == 0)
            {
                await DisplayAlert("NZip", "The selected entry contains no files.", "Close");
                return;
            }
            var suggested = Path.GetFileNameWithoutExtension(contextItem.Name);
            await CompressPathsAsync(files, temporaryRoot, sevenZip, locked, suggested);
        }
        catch (Exception ex)
        {
            SetBusy(false, "Could not prepare selected entries.");
            await DisplayAlert("Compress selection", ex.Message, "Close");
        }
        finally
        {
            TryDeleteDirectory(temporaryRoot);
        }
    }

    private async void OnPreviewClicked(object sender, EventArgs e)
    {
        var item = EntriesView.SelectedItems.OfType<ArchiveItem>().FirstOrDefault();
        if (item is null)
        {
            await DisplayAlert("Preview", "Select one file in the archive first.", "Close");
            return;
        }
        await PreviewItemAsync(item);
    }

    private async Task PreviewItemAsync(ArchiveItem item)
    {
        if (item.IsDirectory)
        {
            EnterFolder(item);
            return;
        }
        if (IsArchiveEntry(item))
        {
            await OpenNestedArchiveAsync(item);
            return;
        }
        if (string.IsNullOrWhiteSpace(_archivePath)) return;

        var extension = Path.GetExtension(item.Name).ToLowerInvariant();
        var imageTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp" };
        var textTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".txt", ".md", ".markdown", ".rst", ".log", ".csv", ".tsv", ".json", ".jsonl",
              ".xml", ".html", ".htm", ".css", ".scss", ".less", ".js", ".jsx", ".ts", ".tsx",
              ".cs", ".fs", ".vb", ".py", ".pyw", ".sql", ".ini", ".cfg", ".conf", ".yaml",
              ".yml", ".toml", ".sh", ".bash", ".zsh", ".bat", ".cmd", ".ps1", ".java",
              ".kt", ".kts", ".c", ".cc", ".cpp", ".h", ".hpp", ".go", ".rs", ".php",
              ".rb", ".swift", ".dart", ".properties", ".env", ".gitignore", ".dockerfile",
              ".makefile", ".tex", ".bib", ".rst", ".gradle", ".cmake" };

        if (!imageTypes.Contains(extension) && !textTypes.Contains(extension))
        {
            // Delegate formats that NZip does not render itself to the Windows
            // file association, just like opening the same file in File Explorer.
            await OpenExternalEntryAsync(item);
            return;
        }

        try
        {
            if (imageTypes.Contains(extension))
            {
                var imagePath = await ExtractEntryToCacheAsync(item);
                if (!string.IsNullOrWhiteSpace(imagePath))
                    await ShowImagePreviewAsync(item.Name, imagePath);
                return;
            }

            if (!await EnsurePasswordForEntriesAsync([item.Key])) return;
            SetBusy(true, $"Loading preview: {item.Name}…");
            var text = await Task.Run(() =>
                _archiveService.ReadTextEntry(_archivePath, item.Key, _archivePassword, 1048576));
            SetBusy(false, $"Preview: {item.Name}");
            await ShowTextPreviewAsync(item.Name, text);
        }
        catch (Exception ex)
        {
            SetBusy(false, "Preview unavailable.");
            await DisplayAlert("Preview unavailable", ex.Message, "Close");
        }
    }

    private static Grid CreatePreviewHeader(string title, Button close)
    {
        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 12
        };
        header.Add(new Label
        {
            Text = title,
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#EAE6DF"),
            VerticalOptions = LayoutOptions.Center,
            LineBreakMode = LineBreakMode.TailTruncation
        }, 0, 0);
        header.Add(close, 1, 0);
        return header;
    }

    private async Task ShowImagePreviewAsync(string title, string imagePath)
    {
        var close = new Button
        {
            Text = "Close",
            BackgroundColor = Color.FromArgb("#9B7652"),
            TextColor = Color.FromArgb("#F4F0E9"),
            CornerRadius = 10,
            WidthRequest = 100,
            HorizontalOptions = LayoutOptions.End
        };
        var image = new Image
        {
            Source = ImageSource.FromFile(imagePath),
            Aspect = Aspect.AspectFit,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill
        };
        var layout = new Grid
        {
            Padding = 14,
            RowDefinitions = new RowDefinitionCollection
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            },
            RowSpacing = 10
        };
        layout.Add(CreatePreviewHeader(title, close), 0, 0);
        layout.Add(image, 0, 1);

        var page = new ContentPage
        {
            Title = title,
            BackgroundColor = Color.FromArgb("#191A1D"),
            Content = layout
        };
        close.Clicked += async (_, _) => await Navigation.PopModalAsync();
        await Navigation.PushModalAsync(page);
    }

    private async Task ShowTextPreviewAsync(string title, string text)
    {
        var close = new Button
        {
            Text = "Close",
            BackgroundColor = Color.FromArgb("#9B7652"),
            TextColor = Color.FromArgb("#F4F0E9"),
            CornerRadius = 10,
            WidthRequest = 100,
            HorizontalOptions = LayoutOptions.End
        };
        var editor = new Editor
        {
            Text = text,
            IsReadOnly = true,
            AutoSize = EditorAutoSizeOption.Disabled,
            BackgroundColor = Color.FromArgb("#242529"),
            TextColor = Color.FromArgb("#E6E2DA"),
            FontSize = 13,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill
        };
        var layout = new Grid
        {
            Padding = 14,
            RowDefinitions = new RowDefinitionCollection
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            },
            RowSpacing = 10
        };
        layout.Add(CreatePreviewHeader(title, close), 0, 0);
        layout.Add(editor, 0, 1);

        var page = new ContentPage
        {
            Title = title,
            BackgroundColor = Color.FromArgb("#191A1D"),
            Content = layout
        };
        close.Clicked += async (_, _) => await Navigation.PopModalAsync();
        await Navigation.PushModalAsync(page);
    }

    private async void OnContextOpenClicked(object sender, EventArgs e)
    {
        var item = GetContextItem(sender);
        if (item is not null) await OpenArchiveEntryAsync(item);
    }

    private ArchiveItem? GetSelectedEntry()
    {
        return EntriesView.SelectedItems.OfType<ArchiveItem>().FirstOrDefault();
    }

    private async void OnOpenSelectedClicked(object sender, EventArgs e)
    {
        var item = GetSelectedEntry();
        if (item is null)
        {
            await DisplayAlert("Open", "Select a file or folder in the archive first.", "Close");
            return;
        }
        await OpenArchiveEntryAsync(item);
    }

    private async void OnOpenWithSelectedClicked(object sender, EventArgs e)
    {
        var item = GetSelectedEntry();
        if (item is null)
        {
            await DisplayAlert("Open with", "Select a file in the archive first.", "Close");
            return;
        }
        if (item.IsDirectory)
        {
            EnterFolder(item);
            return;
        }
        if (IsArchiveEntry(item))
        {
            await OpenNestedArchiveAsync(item);
            return;
        }
        await OpenExternalEntryAsync(item, chooseApp: true);
    }

    private async void OnEditCopyClicked(object sender, EventArgs e)
    {
        var item = GetSelectedEntry();
        if (item is null)
        {
            await DisplayAlert("Edit copy", "Select a file in the archive first.", "Close");
            return;
        }
        await EditArchiveEntryCopyAsync(item);
    }

    private async void OnContextEditCopyClicked(object sender, EventArgs e)
    {
        var item = GetContextItem(sender);
        if (item is not null) await EditArchiveEntryCopyAsync(item);
    }

    private async void OnContextPreviewClicked(object sender, EventArgs e)
    {
        var item = GetContextItem(sender);
        if (item is not null) await PreviewItemAsync(item);
    }

    private async void OnEntryDoubleTapped(object sender, TappedEventArgs e)
    {
        if (sender is not BindableObject view || view.BindingContext is not ArchiveItem item)
            return;

        // Enter/double-click: enter folders, browse nested archives, launch ordinary files.
        if (item.IsDirectory)
        {
            EnterFolder(item);
            return;
        }

        if (IsArchiveEntry(item))
        {
            await OpenNestedArchiveAsync(item);
            return;
        }

        await OpenArchiveEntryAsync(item);
    }

    private async Task<string?> ExtractEntryToCacheAsync(ArchiveItem item)
    {
        if (string.IsNullOrWhiteSpace(_archivePath))
            throw new InvalidOperationException("Open an archive first.");
        if (item.IsDirectory)
            throw new InvalidOperationException("Select a file, not a folder.");

        if (!await EnsurePasswordForEntriesAsync([item.Key])) return null;

        var tempRoot = Path.Combine(FileSystem.CacheDirectory, "NZip.Opened",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            SetBusy(true, $"Preparing {item.Name}…");
            var progress = CreateProgress();
            await Task.Run(() => _archiveService.Extract(_archivePath, tempRoot, [item.Key],
                _archivePassword, (percent, label) => progress.Report((percent, label))));

            var relative = item.RelativePath.Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar);
            var extractedPath = Path.GetFullPath(Path.Combine(tempRoot, relative));
            var rootPrefix = Path.GetFullPath(tempRoot).TrimEnd(Path.DirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!extractedPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(extractedPath))
                throw new InvalidDataException("The selected file could not be prepared safely.");

            SetBusy(false, $"Ready: {item.Name}");
            return extractedPath;
        }
        catch
        {
            TryDeleteDirectory(tempRoot);
            SetBusy(false, "Could not prepare the selected file.");
            throw;
        }
    }

    private static bool IsArchiveEntry(ArchiveItem item)
    {
        var extension = Path.GetExtension(item.Name);
        return extension.Equals(".rar", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".7z", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".tar", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".gz", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".tgz", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".bz2", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".xz", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".lz", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".lzma", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".zst", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".cab", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".iso", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".wim", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".tbz", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".tbz2", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".txz", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".tzst", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".arj", StringComparison.OrdinalIgnoreCase);
    }

    private async Task OpenNestedArchiveAsync(ArchiveItem item)
    {
        if (string.IsNullOrWhiteSpace(_archivePath)) return;
        var extractedPath = await ExtractEntryToCacheAsync(item);
        if (string.IsNullOrWhiteSpace(extractedPath)) return;

        var previous = new ArchiveState(
            _archivePath,
            _archivePassword,
            _allItems.ToList(),
            _archiveDisplayName,
            _currentFolderPrefix,
            ArchiveFormatLabel.Text,
            ArchiveSummaryLabel.Text);

        await OpenArchivePathAsync(extractedPath, item.Name, isNestedArchive: true);
        if (string.Equals(_archivePath, extractedPath, StringComparison.OrdinalIgnoreCase))
        {
            _archiveHistory.Push(previous);
            SetBusy(false, $"Opened nested archive: {item.Name}");
            RefreshArchiveLocation();
        }
        else
        {
            TryDeleteDirectory(Path.GetDirectoryName(extractedPath)!);
        }
    }

    private void EnterFolder(ArchiveItem item)
    {
        if (!item.IsDirectory) return;
        _currentFolderPrefix = item.Key.TrimEnd('/') + "/";
        EntriesView.SelectedItems.Clear();
        SearchEntry.Text = string.Empty;
        ApplyFilter(string.Empty);
        SetBusy(false, $"Folder: {item.Name}");
    }

    private async void OnGoUpClicked(object sender, EventArgs e)
    {
        if (_busy) return;
        if (!string.IsNullOrWhiteSpace(SearchEntry.Text))
            SearchEntry.Text = string.Empty;

        if (!string.IsNullOrEmpty(_currentFolderPrefix))
        {
            var segments = _currentFolderPrefix.TrimEnd('/').Split('/');
            _currentFolderPrefix = segments.Length <= 1
                ? string.Empty
                : string.Join("/", segments[..^1]) + "/";
            EntriesView.SelectedItems.Clear();
            ApplyFilter(string.Empty);
            SetBusy(false, string.IsNullOrEmpty(_currentFolderPrefix)
                ? $"Back to {_archiveDisplayName}"
                : $"Folder: {_currentFolderPrefix.TrimEnd('/')}");
            return;
        }

        if (_archiveHistory.Count > 0)
        {
            var currentArchivePath = _archivePath;
            var previous = _archiveHistory.Pop();
            _archivePath = previous.ArchivePath;
            _archivePassword = previous.Password;
            _allItems = previous.Items;
            _archiveDisplayName = previous.DisplayName;
            _currentFolderPrefix = previous.CurrentFolderPrefix;
            ArchiveFormatLabel.Text = previous.FormatLabel;
            ArchiveSummaryLabel.Text = previous.SummaryLabel;
            EntriesView.SelectedItems.Clear();
            ApplyFilter(string.Empty);

            if (!string.IsNullOrWhiteSpace(currentArchivePath) && IsInsideNZipCache(currentArchivePath))
                TryDeleteDirectory(Path.GetDirectoryName(currentArchivePath)!);

            SetBusy(false, $"Back to {_archiveDisplayName}");
            return;
        }

        await DisplayAlert("NZip", "You are already at the archive root.", "Close");
    }

    private List<ArchiveItem> GetCurrentFolderItems()
    {
        var prefix = _currentFolderPrefix;
        var result = new Dictionary<string, ArchiveItem>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in _allItems)
        {
            var key = item.Key.TrimStart('/');
            if (!key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;

            var remaining = key[prefix.Length..].TrimStart('/');
            if (remaining.Length == 0) continue;

            var separator = remaining.IndexOf('/');
            if (item.IsDirectory || separator >= 0)
            {
                var folderName = separator >= 0 ? remaining[..separator] : remaining.TrimEnd('/');
                if (folderName.Length == 0) continue;
                var folderKey = prefix + folderName + "/";
                if (!result.ContainsKey(folderKey))
                {
                    result[folderKey] = new ArchiveItem
                    {
                        Key = folderKey,
                        Name = folderName,
                        RelativePath = folderKey,
                        TypeText = "Folder",
                        Icon = "📁",
                        IsDirectory = true
                    };
                }
            }
            else
            {
                result[item.Key] = item;
            }
        }

        return result.Values
            .OrderByDescending(item => item.IsDirectory)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void RefreshArchiveLocation()
    {
        var location = string.IsNullOrWhiteSpace(_archiveDisplayName)
            ? "ARCHIVE CONTENTS"
            : _archiveDisplayName;
        var subfolder = _currentFolderPrefix.Trim('/');
        if (!string.IsNullOrEmpty(subfolder))
            location += "  ›  " + subfolder.Replace("/", "  ›  ");
        ArchiveLocationLabel.Text = location;
        GoUpButton.IsEnabled = !string.IsNullOrEmpty(_currentFolderPrefix) || _archiveHistory.Count > 0;
    }

    private async Task OpenArchiveEntryAsync(ArchiveItem item)
    {
        if (item.IsDirectory)
        {
            EnterFolder(item);
            return;
        }

        if (IsArchiveEntry(item))
        {
            await OpenNestedArchiveAsync(item);
            return;
        }

        // Enter opens ordinary files with their registered desktop/mobile app.
        // View is a separate command for NZip's internal preview.
        await OpenExternalEntryAsync(item);
    }

    private static bool NeedsExecutionWarning(ArchiveItem item)
    {
        var extension = Path.GetExtension(item.Name);
        return new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".msi", ".msp", ".msu", ".msix", ".msixbundle",
            ".appx", ".appxbundle", ".com", ".scr", ".bat", ".cmd", ".ps1",
            ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta",
            ".reg", ".lnk", ".url"
        }.Contains(extension);
    }

    private async Task<bool> ConfirmExternalOpenAsync(ArchiveItem item)
    {
        if (!NeedsExecutionWarning(item)) return true;
        return await DisplayAlert("Open potentially executable file?",
            $"{item.Name} may run code or open an external location. Only continue if you trust the source.",
            "Open anyway", "Cancel");
    }

    private static bool IsWindowsInstallerFile(string extension) =>
        new[] { ".exe", ".msi", ".msp", ".msu", ".msix", ".msixbundle", ".appx", ".appxbundle" }
            .Contains(extension, StringComparer.OrdinalIgnoreCase);

    private async Task LaunchLocalFileAsync(ArchiveItem item, string path, bool chooseApp = false)
    {
#if WINDOWS
        var extension = Path.GetExtension(path);

        // Route Windows Installer packages through their native installer UI.
        // This keeps MSI/MSP/MSU installation behaviour consistent with Explorer.
        if (!chooseApp && extension.Equals(".msi", StringComparison.OrdinalIgnoreCase))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "msiexec.exe",
                UseShellExecute = true,
                ArgumentList = { "/i", path }
            });
            SetBusy(false, $"Started Windows Installer for {item.Name}.");
            return;
        }
        if (!chooseApp && extension.Equals(".msp", StringComparison.OrdinalIgnoreCase))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "msiexec.exe",
                UseShellExecute = true,
                ArgumentList = { "/p", path }
            });
            SetBusy(false, $"Started Windows Installer patch for {item.Name}.");
            return;
        }
        if (!chooseApp && extension.Equals(".msu", StringComparison.OrdinalIgnoreCase))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "wusa.exe",
                UseShellExecute = true,
                ArgumentList = { path }
            });
            SetBusy(false, $"Started Windows Update Standalone Installer for {item.Name}.");
            return;
        }

        // Use the Windows Shell association first: DOC/DOCX, PDF, images, media,
        // EXE setup programs and MSIX/AppX packages all go to their registered
        // Windows application or installer. Do not rename or convert source files.
        if (!chooseApp)
        {
            try
            {
                var association = WindowsFileAssociationService.Inspect(path);
                Process.Start(new ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true,
                    Verb = "open"
                });
                var appName = association.DefaultApplication;
                SetBusy(false, IsWindowsInstallerFile(extension)
                    ? $"Started the Windows installer for {item.Name}."
                    : string.IsNullOrWhiteSpace(appName)
                        ? $"Opened {item.Name} with its Windows app."
                        : $"Opened {item.Name} with {appName}.");
                return;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                // No default handler: fall through to Windows' installed-app picker.
            }
        }

        var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(path);
        var launchOptions = new Windows.System.LauncherOptions
        {
            DisplayApplicationPicker = true
        };
        var launched = await Windows.System.Launcher.LaunchFileAsync(file, launchOptions);

        if (!launched)
            throw new InvalidOperationException(
                "Windows has no compatible app for this file. Install one, or choose another app in Open with…");
#else
        var request = new Microsoft.Maui.ApplicationModel.OpenFileRequest(
            $"Open {item.Name}",
            new Microsoft.Maui.Storage.ReadOnlyFile(path));
        var launched = await Microsoft.Maui.ApplicationModel.Launcher.Default.OpenAsync(request);
        if (!launched)
            throw new InvalidOperationException("No installed app can open this file type.");
#endif
        SetBusy(false, chooseApp
            ? $"Choose an app for {item.Name}."
            : $"Opened {item.Name} with its associated app.");
    }

    private async Task OpenExternalEntryAsync(ArchiveItem item, bool chooseApp = false)
    {
        if (item.IsDirectory)
        {
            EnterFolder(item);
            return;
        }

        if (IsArchiveEntry(item))
        {
            await OpenNestedArchiveAsync(item);
            return;
        }

        if (!await ConfirmExternalOpenAsync(item)) return;

        try
        {
            var path = await ExtractEntryToCacheAsync(item);
            if (string.IsNullOrWhiteSpace(path)) return;
            await LaunchLocalFileAsync(item, path, chooseApp);
        }
        catch (Exception ex)
        {
            SetBusy(false, "Could not open the selected file.");
            await DisplayAlert("Open file",
                $"NZip could not open \"{item.Name}\".\n\n{ex.Message}",
                "Close");
        }
    }

    private async Task EditArchiveEntryCopyAsync(ArchiveItem item)
    {
        if (item.IsDirectory)
        {
            await DisplayAlert("Edit copy", "Choose a file, not a folder.", "Close");
            return;
        }
        if (IsArchiveEntry(item))
        {
            await OpenNestedArchiveAsync(item);
            return;
        }
        if (string.IsNullOrWhiteSpace(_archivePath)) return;
        if (!await ConfirmExternalOpenAsync(item)) return;
        if (!await EnsurePasswordForEntriesAsync([item.Key])) return;

        try
        {
            var picked = await FolderPicker.Default.PickAsync();
            if (!picked.IsSuccessful)
            {
                if (picked.Exception is not null)
                    await DisplayAlert("Choose destination", picked.Exception.Message, "Close");
                return;
            }

            var root = Path.GetFullPath(picked.Folder.Path);
            var relative = item.RelativePath.Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar);
            var target = Path.GetFullPath(Path.Combine(root, relative));
            var prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                await DisplayAlert("Edit copy", "The archive entry has an unsafe path.", "Close");
                return;
            }

            if (File.Exists(target) &&
                !await DisplayAlert("Replace existing file?",
                    $"A file named {Path.GetFileName(target)} already exists in the destination. Replace it?",
                    "Replace", "Cancel"))
                return;

            SetBusy(true, $"Extracting editable copy: {item.Name}…");
            var progress = CreateProgress();
            await Task.Run(() => _archiveService.Extract(_archivePath, root, [item.Key],
                _archivePassword, (percent, label) => progress.Report((percent, label))));
            if (!File.Exists(target))
                throw new FileNotFoundException("The editable copy was not created.", target);

            SetBusy(false, $"Editable copy ready: {item.Name}");
            await LaunchLocalFileAsync(item, target);
            await DisplayAlert("Edit copy",
                $"A separate copy was opened. Saving changes will update this extracted copy, not the original archive.\\n\\n{target}",
                "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Could not create editable copy.");
            await DisplayAlert("Edit copy error", ex.Message, "Close");
        }
    }

    private async Task ShowWindowsAppInfoAsync(ArchiveItem item)
    {
        if (item.IsDirectory)
        {
            EnterFolder(item);
            return;
        }

        if (IsArchiveEntry(item))
        {
            await DisplayAlert("NZip archive",
                $"{item.Name} is an archive. NZip can browse it directly inside this window.",
                "Close");
            return;
        }

        try
        {
            var path = await ExtractEntryToCacheAsync(item);
            if (string.IsNullOrWhiteSpace(path)) return;

#if WINDOWS
            var association = WindowsFileAssociationService.Inspect(path);
            var appName = association.DefaultApplication;
            var details = $"File: {item.Name}{Environment.NewLine}" +
                $"Type: {association.FileType}{Environment.NewLine}" +
                $"Extension: {association.Extension}{Environment.NewLine}" +
                $"Windows app: {(string.IsNullOrWhiteSpace(appName) ? "No default app assigned" : appName)}";

            var actions = association.HasDefaultApplication
                ? new[] { "Open with default app", "Choose another installed app" }
                : new[] { "Choose an installed app" };
            var choice = await DisplayActionSheet(details, "Close", null, actions);

            if (choice == "Open with default app")
            {
                if (await ConfirmExternalOpenAsync(item))
                    await LaunchLocalFileAsync(item, path);
            }
            else if (choice == "Choose another installed app" ||
                     choice == "Choose an installed app")
            {
                if (await ConfirmExternalOpenAsync(item))
                    await LaunchLocalFileAsync(item, path, chooseApp: true);
            }
#else
            await DisplayAlert("File information",
                $"File: {item.Name}{Environment.NewLine}Type: {item.TypeText}{Environment.NewLine}" +
                $"Size: {item.SizeText}{Environment.NewLine}Open with: Android installed apps",
                "Close");
#endif
        }
        catch (Exception ex)
        {
            SetBusy(false, "Could not inspect the file association.");
            await DisplayAlert("File information", ex.Message, "Close");
        }
    }

    private async void OnContextAppInfoClicked(object sender, EventArgs e)
    {
        var item = GetContextItem(sender);
        if (item is not null) await ShowWindowsAppInfoAsync(item);
    }

    private async void OnContextOpenWithClicked(object sender, EventArgs e)
    {
        var item = (sender as MenuFlyoutItem)?.CommandParameter as ArchiveItem;
        if (item is null) return;

        if (item.IsDirectory)
        {
            EnterFolder(item);
            return;
        }

        if (IsArchiveEntry(item))
        {
            await OpenNestedArchiveAsync(item);
            return;
        }

        await OpenExternalEntryAsync(item, chooseApp: true);
    }

    private async void OnEntryOpenButtonClicked(object sender, EventArgs e)
    {
        var item = (sender as Button)?.CommandParameter as ArchiveItem;
        if (item is not null) await OpenArchiveEntryAsync(item);
    }

    private void OnFindClicked(object sender, EventArgs e)
    {
        SearchEntry.Focus();
    }

    private async void OnVirusScanClicked(object sender, EventArgs e)
    {
        if (_busy) return;
#if WINDOWS
        if (string.IsNullOrWhiteSpace(_archivePath))
        {
            await DisplayAlert("Virus Scan", "Open an archive first.", "Close");
            return;
        }

        var selected = EntriesView.SelectedItems.OfType<ArchiveItem>()
            .Select(item => item.Key)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (selected.Length == 0 &&
            !await DisplayAlert("Scan entire archive",
                "No entries are selected. Extract the archive contents to a temporary folder and scan every file with Microsoft Defender?",
                "Scan all", "Cancel"))
            return;

        await ScanArchiveEntriesAsync(selected.Length == 0 ? null : selected);
#else
        await DisplayAlert("Virus Scan",
            "The built-in Virus Scan integration currently uses Microsoft Defender on Windows. On Android, use the security app installed on your device.",
            "Close");
#endif
    }

    private async void OnContextVirusScanClicked(object sender, EventArgs e)
    {
        var item = (sender as MenuFlyoutItem)?.CommandParameter as ArchiveItem;
        if (item is null || _busy) return;
#if WINDOWS
        if (string.IsNullOrWhiteSpace(_archivePath)) return;
        await ScanArchiveEntriesAsync([item.Key]);
#else
        await DisplayAlert("Virus Scan",
            "The built-in Virus Scan integration currently uses Microsoft Defender on Windows. On Android, use the security app installed on your device.",
            "Close");
#endif
    }

#if WINDOWS
    private async Task ScanArchiveEntriesAsync(IReadOnlyCollection<string>? selected)
    {
        if (string.IsNullOrWhiteSpace(_archivePath) || _busy) return;

        var defender = FindMicrosoftDefenderCommand();
        if (defender is null)
        {
            await DisplayAlert("Microsoft Defender not found",
                "NZip could not find Microsoft Defender's MpCmdRun.exe. Enable Microsoft Defender Antivirus or use Windows Security to scan the extracted files.",
                "Close");
            return;
        }

        if (!await EnsurePasswordForEntriesAsync(selected)) return;

        var scanRoot = Path.Combine(FileSystem.CacheDirectory, "NZip.VirusScan",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scanRoot);

        try
        {
            SetBusy(true, "Extracting archive contents for virus scan…");
            var progress = CreateProgress();
            await Task.Run(() => _archiveService.Extract(
                _archivePath, scanRoot, selected, _archivePassword,
                (percent, label) => progress.Report((percent, label))));

            SetBusy(false, "Ready to scan with Microsoft Defender.");

            var confirmed = await DisplayAlert("Microsoft Defender",
                "Windows will scan the extracted archive contents. A User Account Control permission prompt may appear. NZip does not include its own antivirus engine.",
                "Start scan", "Cancel");
            if (!confirmed) return;

            SetBusy(true, "Microsoft Defender is scanning the archive contents…");
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = defender,
                    Arguments = $"-Scan -ScanType 3 -File \"{scanRoot}\"",
                    WorkingDirectory = Path.GetDirectoryName(defender)
                        ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    UseShellExecute = true,
                    Verb = "runas",
                    CreateNoWindow = false
                }
            };

            if (!process.Start())
                throw new InvalidOperationException("Microsoft Defender scan could not be started.");

            await process.WaitForExitAsync();
            var exitCode = process.ExitCode;
            SetBusy(false, "Microsoft Defender scan finished.");

            if (exitCode == 0)
            {
                await DisplayAlert("Virus Scan finished",
                    "Microsoft Defender completed the custom scan. Exit code 0 means no malware was found, or detected malware was successfully remediated. Check Windows Security → Protection history for details.",
                    "Done");
            }
            else if (exitCode == 2)
            {
                await DisplayAlert("Check Windows Security",
                    "Microsoft Defender reported malware that needs action, or a scan error occurred. Open Windows Security → Protection history to review the exact result.",
                    "Close");
            }
            else
            {
                await DisplayAlert("Scan result",
                    $"Microsoft Defender returned exit code {exitCode}. Open Windows Security → Protection history to inspect the scan details.",
                    "Close");
            }
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            SetBusy(false, "Virus scan cancelled.");
            await DisplayAlert("Virus Scan cancelled",
                "The Windows permission prompt was cancelled, so the scan did not run.",
                "Close");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Virus scan could not be completed.");
            await DisplayAlert("Virus Scan error", ex.Message, "Close");
        }
        finally
        {
            TryDeleteDirectory(scanRoot);
        }
    }

    private static string? FindMicrosoftDefenderCommand()
    {
        var commonData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var platformRoot = Path.Combine(commonData, "Microsoft", "Windows Defender", "Platform");

        if (Directory.Exists(platformRoot))
        {
            foreach (var folder in Directory.GetDirectories(platformRoot)
                         .OrderByDescending(Directory.GetLastWriteTimeUtc))
            {
                var candidate = Path.Combine(folder, "MpCmdRun.exe");
                if (File.Exists(candidate)) return candidate;
            }
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var inbox = Path.Combine(programFiles, "Windows Defender", "MpCmdRun.exe");
        return File.Exists(inbox) ? inbox : null;
    }
#endif

    private async void OnInfoClicked(object sender, EventArgs e)
    {
#if WINDOWS
        var selectedItem = GetSelectedEntry();
        if (selectedItem is not null)
        {
            await ShowWindowsAppInfoAsync(selectedItem);
            return;
        }
#endif
        if (string.IsNullOrWhiteSpace(_archivePath))
        {
            await DisplayAlert("Archive information", "Open an archive first.", "Close");
            return;
        }

        var files = _allItems.Where(item => !item.IsDirectory).ToList();
        var folders = _allItems.Count(item => item.IsDirectory);
        var totalSize = files.Sum(item => item.Size);
        var archiveSize = File.Exists(_archivePath) ? new FileInfo(_archivePath).Length : 0;
        var details = $"Format: {ArchiveFormatLabel.Text}{Environment.NewLine}" +
            $"Files: {files.Count}{Environment.NewLine}" +
            $"Folders: {folders}{Environment.NewLine}" +
            $"Unpacked size: {ArchiveItem.FormatSize(totalSize)}{Environment.NewLine}" +
            $"Archive size: {ArchiveItem.FormatSize(archiveSize)}{Environment.NewLine}" +
            $"Location: {_archivePath}";
        await DisplayAlert("Archive information", details, "Close");
    }

    private async void OnContextExtractToClicked(object sender, EventArgs e)
    {
        var item = GetContextItem(sender);
        if (item is not null) await ExtractContextItemAsync(item, chooseFolder: true);
    }

    private async void OnContextExtractHereClicked(object sender, EventArgs e)
    {
        var item = GetContextItem(sender);
        if (item is null || string.IsNullOrWhiteSpace(_archivePath)) return;
        var parent = Path.GetDirectoryName(_archivePath);
        if (string.IsNullOrWhiteSpace(parent)) return;
        var archiveName = Path.GetFileNameWithoutExtension(_archivePath);
        var target = Path.Combine(parent, archiveName);
        await ExtractToPathAsync([item.Key], target, item.IsDirectory
            ? "Extracting this folder only…"
            : "Extracting this file…");
    }

    private async Task ExtractContextItemAsync(ArchiveItem item, bool chooseFolder)
    {
        if (string.IsNullOrWhiteSpace(_archivePath)) return;
        var folder = await FolderPicker.Default.PickAsync();
        if (!folder.IsSuccessful)
        {
            if (folder.Exception is not null)
                await DisplayAlert("Folder selection", folder.Exception.Message, "Close");
            return;
        }
        await ExtractToPathAsync([item.Key], folder.Folder.Path,
            item.IsDirectory ? "Extracting this folder only…" : "Extracting selected file…");
    }

    private async void OnContextZipClicked(object sender, EventArgs e)
    {
        var item = GetContextItem(sender);
        if (item is not null) await CompressArchiveSelectionAsync(item, sevenZip: false, locked: false);
    }

    private async void OnContextSevenZipClicked(object sender, EventArgs e)
    {
        var item = GetContextItem(sender);
        if (item is not null) await CompressArchiveSelectionAsync(item, sevenZip: true, locked: false);
    }

    private async void OnContextLockClicked(object sender, EventArgs e)
    {
        var item = GetContextItem(sender);
        if (item is not null) await CompressArchiveSelectionAsync(item, sevenZip: true, locked: true);
    }

    private async void OnContextLockZipClicked(object sender, EventArgs e)
    {
        var item = GetContextItem(sender);
        if (item is not null) await CompressArchiveSelectionAsync(item, sevenZip: false, locked: true);
    }

    private ArchiveItem? GetContextItem(object sender) =>
        (sender as MenuFlyoutItem)?.CommandParameter as ArchiveItem;

    private string[] GetContextSelection(ArchiveItem contextItem)
    {
        var selected = EntriesView.SelectedItems.OfType<ArchiveItem>()
            .Select(item => item.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (!selected.Contains(contextItem.Key, StringComparer.OrdinalIgnoreCase))
            selected = [contextItem.Key];
        return selected.ToArray();
    }

    private async Task<string?> PromptPasswordAsync(string title, string message)
    {
        var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entry = new Entry
        {
            Placeholder = "Enter password",
            IsPassword = true,
            Keyboard = Keyboard.Password,
            ReturnType = ReturnType.Done,
            TextColor = Color.FromArgb("#E6E2DA"),
            PlaceholderColor = Color.FromArgb("#A29D95"),
            BackgroundColor = Color.FromArgb("#242529")
        };

        var cancel = new Button
        {
            Text = "Cancel",
            BackgroundColor = Color.FromArgb("#303136"),
            TextColor = Color.FromArgb("#E3DED5"),
            CornerRadius = 10
        };
        var confirm = new Button
        {
            Text = "Continue",
            BackgroundColor = Color.FromArgb("#9B7652"),
            TextColor = Color.FromArgb("#F4F0E9"),
            CornerRadius = 10
        };

        var buttons = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            },
            ColumnSpacing = 10
        };
        buttons.Add(cancel, 0, 0);
        buttons.Add(confirm, 1, 0);

        var card = new Border
        {
            BackgroundColor = Color.FromArgb("#242529"),
            Stroke = Color.FromArgb("#5D5145"),
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 },
            Padding = 20,
            Content = new VerticalStackLayout
            {
                Spacing = 14,
                Children =
                {
                    new Label { Text = title, FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#EAE6DF") },
                    new Label { Text = message, FontSize = 12, TextColor = Color.FromArgb("#C6BEB5") },
                    entry,
                    buttons
                }
            }
        };

        var page = new ContentPage
        {
            BackgroundColor = Color.FromArgb("#AA000000"),
            Content = new Grid
            {
                Padding = 22,
                VerticalOptions = LayoutOptions.Center,
                HorizontalOptions = LayoutOptions.Center,
                Children = { card }
            }
        };

        async Task FinishAsync(string? value)
        {
            if (result.Task.IsCompleted) return;
            result.TrySetResult(value);
            try { await Navigation.PopModalAsync(); } catch { }
        }

        cancel.Clicked += async (_, _) => await FinishAsync(null);
        confirm.Clicked += async (_, _) => await FinishAsync(entry.Text);
        entry.Completed += async (_, _) => await FinishAsync(entry.Text);
        page.Disappearing += (_, _) => result.TrySetResult(null);

        await Navigation.PushModalAsync(page);
        return await result.Task;
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => ApplyFilter(e.NewTextValue);

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        VisibleCountLabel.Text = $"{_visibleItems.Count} items · {e.CurrentSelection.Count} selected";
    }

    private void ApplyFilter(string? query)
    {
        var term = (query ?? string.Empty).Trim();
        var filtered = string.IsNullOrEmpty(term)
            ? GetCurrentFolderItems()
            : _allItems.Where(item =>
                item.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                item.RelativePath.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                item.TypeText.Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(item => item.IsDirectory)
                .ThenBy(item => item.RelativePath, StringComparer.OrdinalIgnoreCase)
                .ToList();

        _visibleItems.Clear();
        foreach (var item in filtered) _visibleItems.Add(item);
        VisibleCountLabel.Text = $"{_visibleItems.Count} items";
        RefreshArchiveLocation();
    }

    private IProgress<(int Percent, string Label)> CreateProgress() =>
        new Progress<(int Percent, string Label)>(value =>
            MainThread.BeginInvokeOnMainThread(() => UpdateProgress(value.Percent, value.Label)));

    private void SetBusy(bool busy, string status)
    {
        _busy = busy;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            StatusLabel.Text = status;
            TaskProgress.IsVisible = busy;
            if (!busy)
            {
                TaskProgress.Progress = 0;
                ProgressLabel.Text = string.Empty;
            }
        });
    }

    private void UpdateProgress(int percent, string label)
    {
        TaskProgress.Progress = Math.Clamp(percent, 0, 100) / 100d;
        ProgressLabel.Text = $"{percent}%";
        StatusLabel.Text = label;
    }

    private static bool LooksLikePasswordProblem(Exception error)
    {
        for (Exception? current = error; current is not null; current = current.InnerException)
        {
            if (current is CryptographicException ||
                current.GetType().Name.Contains("CryptographicException", StringComparison.OrdinalIgnoreCase) ||
                current.GetType().Name.Contains("DataError", StringComparison.OrdinalIgnoreCase)) return true;
            if (current.Message.Contains("password", StringComparison.OrdinalIgnoreCase) ||
                current.Message.Contains("encrypted", StringComparison.OrdinalIgnoreCase) ||
                current.Message.Contains("decrypt", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static string GetFormat(string name)
    {
        var lower = name.ToLowerInvariant();
        if (lower.EndsWith(".rar")) return "RAR";
        if (lower.EndsWith(".7z")) return "7Z";
        if (lower.EndsWith(".tar.gz") || lower.EndsWith(".tgz")) return "TAR.GZ";
        if (lower.EndsWith(".tar")) return "TAR";
        if (lower.EndsWith(".gz")) return "GZIP";
        if (lower.EndsWith(".bz2")) return "BZIP2";
        if (lower.EndsWith(".xz")) return "XZ";
        if (lower.EndsWith(".zip")) return "ZIP";
        return Path.GetExtension(name).TrimStart('.').ToUpperInvariant();
    }

    private static bool IsInsideNZipCache(string path) =>
        path.StartsWith(FileSystem.CacheDirectory, StringComparison.OrdinalIgnoreCase);

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Temporary archive work is best-effort cleanup.
        }
    }
}
