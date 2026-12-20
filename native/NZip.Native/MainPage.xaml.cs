using System.Collections.ObjectModel;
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
    private bool _busy;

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
            await OpenArchivePathAsync(externalPath, Path.GetFileName(externalPath));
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
            ? new Thickness(10, 8, 10, 8)
            : new Thickness(22, 16, 22, 12);
        RootGrid.RowSpacing = compact ? 8 : 11;
        HeaderPanel.Padding = compact
            ? new Thickness(10, 8)
            : new Thickness(16, 12);
        LogoImage.WidthRequest = compact ? 48 : 60;
        LogoImage.HeightRequest = compact ? 48 : 60;
        HeaderTagline.IsVisible = width >= 390;
        foreach (var button in ActionsPanel.Children.OfType<Button>())
        {
            button.WidthRequest = compact ? Math.Max(124, (width - 32) / 2) : 112;
            button.FontSize = compact ? 11 : 12;
            button.Padding = compact ? new Thickness(10, 8) : new Thickness(15, 10);
        }
    }

    private async Task OpenArchivePathAsync(string localPath, string displayName)
    {
        if (_busy || !File.Exists(localPath)) return;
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

            _archivePath = localPath;
            _archivePassword = password;
            ArchiveFormatLabel.Text = GetFormat(displayName);
            ArchiveFormatLabel.TextColor = Color.FromArgb("#E2AC5C");
            var files = _allItems.Where(item => !item.IsDirectory).ToList();
            var size = files.Sum(item => item.Size);
            ArchiveSummaryLabel.Text = $"{files.Count} files · {ArchiveItem.FormatSize(size)}";
            EntriesView.SelectedItems.Clear();
            ApplyFilter(SearchEntry.Text);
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
            var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Open archive" });
            if (picked is null) return;
            var localPath = await CopyPickedFileToCacheAsync(picked);
            await OpenArchivePathAsync(localPath, picked.FileName);
        }
        catch (Exception ex)
        {
            SetBusy(false, "Could not open archive.");
            await DisplayAlert("NZip", ex.Message, "Close");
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

        var action = await DisplayActionSheet("Create archive", "Cancel", null,
            "Files → ZIP", "Folder → ZIP", "Files → Locked ZIP",
            "Folder → Locked ZIP", "Files → 7Z", "Folder → 7Z",
            "Files → Locked 7Z", "Folder → Locked 7Z");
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
        }
    }

    private async Task CreateFromFilesAsync(bool sevenZip, bool locked)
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
                await CompressPathsAsync(localPaths, temporaryRoot, sevenZip, locked, suggested);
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

    private async Task CreateFromFolderAsync(bool sevenZip, bool locked)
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

            await CreateFromFolderPathAsync(folder.Folder.Path, sevenZip, locked);
        }
        catch (Exception ex)
        {
            SetBusy(false, "Folder compression failed.");
            await DisplayAlert("Compress folder", ex.Message, "Close");
        }
    }

    private async Task CreateFromFolderPathAsync(string sourceFolder, bool sevenZip, bool locked)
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
                new DirectoryInfo(sourceFolder).Name);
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
        foreach (var extension in new[] { ".tar.gz", ".tar.bz2", ".tar.xz", ".tgz", ".zip", ".rar", ".7z", ".tar", ".gz", ".bz2", ".xz" })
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
        bool sevenZip, bool locked, string suggestedName)
    {
        if (files.Count == 0) return;
        var extension = sevenZip ? ".7z" : ".zip";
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
        var name = await DisplayPromptAsync(sevenZip ? "Create 7Z" : "Create ZIP",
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
            await Task.Run(() => _archiveService.CreateArchive(files, outputPath, sevenZip,
                (percent, label) => progress.Report((percent, label)), baseDirectory, password));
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
            await DisplayAlert("Preview", "Folders can be extracted from the item menu.", "Close");
            return;
        }
        if (string.IsNullOrWhiteSpace(_archivePath)) return;

        var extension = Path.GetExtension(item.Name).ToLowerInvariant();
        var imageTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp" };
        var textTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".txt", ".md", ".log", ".csv", ".json", ".xml", ".html", ".htm", ".css",
              ".js", ".ts", ".cs", ".py", ".sql", ".ini", ".cfg", ".yaml", ".yml",
              ".toml", ".sh", ".bat", ".ps1", ".java", ".kt", ".c", ".cpp", ".h",
              ".properties", ".env" };

        if (!imageTypes.Contains(extension) && !textTypes.Contains(extension))
        {
            await DisplayAlert("Preview not available",
                $"{item.Name} does not have an in-app preview yet. Use Open with NZip's device-app option to open it in an installed app.",
                "Close");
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

    private async Task ShowImagePreviewAsync(string title, string imagePath)
    {
        var close = new Button
        {
            Text = "Close",
            BackgroundColor = Color.FromArgb("#B8752E"),
            TextColor = Color.FromArgb("#FFF6E8"),
            CornerRadius = 10,
            WidthRequest = 100,
            HorizontalOptions = LayoutOptions.End
        };
        var page = new ContentPage
        {
            Title = title,
            BackgroundColor = Color.FromArgb("#17130F"),
            Content = new Grid
            {
                Padding = 14,
                RowDefinitions = new RowDefinitionCollection
                {
                    new RowDefinition(GridLength.Auto),
                    new RowDefinition(GridLength.Star)
                },
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitionCollection
                        {
                            new ColumnDefinition(GridLength.Star),
                            new ColumnDefinition(GridLength.Auto)
                        },
                        Children =
                        {
                            new Label
                            {
                                Text = title,
                                FontSize = 15,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Color.FromArgb("#F5EADB"),
                                VerticalOptions = LayoutOptions.Center
                            },
                            close
                        }
                    },
                    new Image
                    {
                        Source = ImageSource.FromFile(imagePath),
                        Aspect = Aspect.Fit,
                        HorizontalOptions = LayoutOptions.Fill,
                        VerticalOptions = LayoutOptions.Fill
                    }
                }
            }
        };
        Grid.SetRow((VisualElement)page.Content.Children[1], 1);
        close.Clicked += async (_, _) => await Navigation.PopModalAsync();
        await Navigation.PushModalAsync(page);
    }

    private async Task ShowTextPreviewAsync(string title, string text)
    {
        var close = new Button
        {
            Text = "Close",
            BackgroundColor = Color.FromArgb("#B8752E"),
            TextColor = Color.FromArgb("#FFF6E8"),
            CornerRadius = 10,
            WidthRequest = 100,
            HorizontalOptions = LayoutOptions.End
        };
        var editor = new Editor
        {
            Text = text,
            IsReadOnly = true,
            AutoSize = EditorAutoSizeOption.Disabled,
            BackgroundColor = Color.FromArgb("#211A13"),
            TextColor = Color.FromArgb("#F3EBDD"),
            FontSize = 13,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill
        };
        var page = new ContentPage
        {
            Title = title,
            BackgroundColor = Color.FromArgb("#17130F"),
            Content = new Grid
            {
                Padding = 14,
                RowDefinitions = new RowDefinitionCollection
                {
                    new RowDefinition(GridLength.Auto),
                    new RowDefinition(GridLength.Star)
                },
                RowSpacing = 10,
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitionCollection
                        {
                            new ColumnDefinition(GridLength.Star),
                            new ColumnDefinition(GridLength.Auto)
                        },
                        Children =
                        {
                            new Label
                            {
                                Text = title,
                                FontSize = 15,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Color.FromArgb("#F5EADB"),
                                VerticalOptions = LayoutOptions.Center
                            },
                            close
                        }
                    },
                    editor
                }
            }
        };
        Grid.SetRow((VisualElement)page.Content.Children[1], 1);
        close.Clicked += async (_, _) => await Navigation.PopModalAsync();
        await Navigation.PushModalAsync(page);
    }

    private async void OnContextOpenClicked(object sender, EventArgs e)
    {
        var item = GetContextItem(sender);
        if (item is not null) await OpenArchiveEntryAsync(item);
    }

    private async void OnContextPreviewClicked(object sender, EventArgs e)
    {
        var item = GetContextItem(sender);
        if (item is not null) await PreviewItemAsync(item);
    }

    private async void OnEntryDoubleTapped(object sender, TappedEventArgs e)
    {
        if (sender is BindableObject view && view.BindingContext is ArchiveItem item && !item.IsDirectory)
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

    private async Task OpenArchiveEntryAsync(ArchiveItem item)
    {
        if (item.IsDirectory)
        {
            await DisplayAlert("Open folder", "Use Extract this item only to extract a folder.", "Close");
            return;
        }

        try
        {
            var path = await ExtractEntryToCacheAsync(item);
            if (string.IsNullOrWhiteSpace(path)) return;

            var request = new Microsoft.Maui.ApplicationModel.OpenFileRequest(
                $"Open {item.Name}",
                new Microsoft.Maui.Storage.ReadOnlyFile(path));
            await Microsoft.Maui.ApplicationModel.Launcher.Default.OpenAsync(request);
            SetBusy(false, $"Opened {item.Name} with your device app.");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Could not open the selected file.");
            await DisplayAlert("Open file", 
                $"No compatible app may be installed, or the file could not be opened.\\n\\n{ex.Message}",
                "Close");
        }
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
            TextColor = Color.FromArgb("#F3EBDD"),
            PlaceholderColor = Color.FromArgb("#9B8A73"),
            BackgroundColor = Color.FromArgb("#211A13")
        };

        var cancel = new Button
        {
            Text = "Cancel",
            BackgroundColor = Color.FromArgb("#30251B"),
            TextColor = Color.FromArgb("#E7DCC9"),
            CornerRadius = 10
        };
        var confirm = new Button
        {
            Text = "Continue",
            BackgroundColor = Color.FromArgb("#B8752E"),
            TextColor = Color.FromArgb("#FFF6E8"),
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
            BackgroundColor = Color.FromArgb("#211A13"),
            Stroke = Color.FromArgb("#6A5035"),
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 },
            Padding = 20,
            Content = new VerticalStackLayout
            {
                Spacing = 14,
                Children =
                {
                    new Label { Text = title, FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#F5EADB") },
                    new Label { Text = message, FontSize = 12, TextColor = Color.FromArgb("#C7B79E") },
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
        var filtered = string.IsNullOrEmpty(term) ? _allItems : _allItems.Where(item =>
            item.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
            item.RelativePath.Contains(term, StringComparison.OrdinalIgnoreCase) ||
            item.TypeText.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

        _visibleItems.Clear();
        foreach (var item in filtered) _visibleItems.Add(item);
        VisibleCountLabel.Text = $"{_visibleItems.Count} items";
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
