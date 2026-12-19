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
        var externalPath = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(File.Exists);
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

    private string? _lastExternalArchivePath;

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
                var entered = await DisplayPromptAsync("Password required",
                    "Enter the archive password. It stays on this device.",
                    "Unlock", "Cancel", placeholder: "Archive password", maxLength: 256,
                    keyboard: Keyboard.Text);
                if (string.IsNullOrEmpty(entered))
                {
                    SetBusy(false, "Password entry cancelled.");
                    return;
                }
                password = entered;
                SetBusy(true, "Unlocking archive…");
                LoadArchive(localPath, password);
            }

            _archivePath = localPath;
            _archivePassword = password;
            var format = GetFormat(displayName);
            ArchiveFormatLabel.Text = format;
            ArchiveFormatLabel.TextColor = Color.FromArgb("#8DAEFF");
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
                    var column = cursor.GetColumnIndex(Android.Provider.OpenableColumns.DisplayName);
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
        try
        {
            var selected = EntriesView.SelectedItems.OfType<ArchiveItem>().Select(item => item.Key)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var useSelection = selected.Length > 0;
            if (!useSelection && !await DisplayAlert("Extract all files", "No files are selected. Extract the entire archive?", "Extract All", "Cancel")) return;
            var folder = await FolderPicker.Default.PickAsync();
            if (!folder.IsSuccessful)
            {
                if (folder.Exception is not null) await DisplayAlert("Folder selection", folder.Exception.Message, "Close");
                return;
            }
            SetBusy(true, useSelection ? "Extracting selected items…" : "Extracting archive…");
            IProgress<(int Percent, string Label)> progress = new Progress<(int Percent, string Label)>(value =>
                MainThread.BeginInvokeOnMainThread(() => UpdateProgress(value.Percent, value.Label)));
            await Task.Run(() => _archiveService.Extract(_archivePath, folder.Folder.Path,
                useSelection ? selected : null, _archivePassword,
                (percent, label) => progress.Report((percent, label))));
            SetBusy(false, $"Extraction completed · {folder.Folder.Path}");
            await DisplayAlert("Extraction complete", $"Files extracted to:{Environment.NewLine}{folder.Folder.Path}", "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Extraction failed.");
            await DisplayAlert("Extraction error", ex.Message, "Close");
        }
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
            SetBusy(true, "Testing data and available checksums…");
            IProgress<(int Percent, string Label)> progress = new Progress<(int Percent, string Label)>(value =>
                MainThread.BeginInvokeOnMainThread(() => UpdateProgress(value.Percent, value.Label)));
            await Task.Run(() => _archiveService.Test(_archivePath, _archivePassword,
                (percent, label) => progress.Report((percent, label))));
            SetBusy(false, "Integrity test passed.");
            await DisplayAlert("Test complete", "Every readable file was decompressed successfully.", "Done");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Archive test failed.");
            await DisplayAlert("Test failed", ex.Message, "Close");
        }
    }

    private async void OnPreviewClicked(object sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_archivePath)) { await DisplayAlert("Preview", "Open an archive first.", "Close"); return; }
        var item = EntriesView.SelectedItems.OfType<ArchiveItem>().FirstOrDefault();
        if (item is null || item.IsDirectory) { await DisplayAlert("Preview", "Select one file to preview.", "Close"); return; }
        try
        {
            var text = await Task.Run(() => _archiveService.ReadTextEntry(_archivePath, item.Key, _archivePassword));
            await DisplayAlert(item.Name, text, "Close");
        }
        catch (Exception ex) { await DisplayAlert("Preview unavailable", ex.Message, "Close"); }
    }

    private async void OnCreateZipClicked(object sender, EventArgs e) => await CreateArchiveAsync(false);
    private async void OnCreateSevenZipClicked(object sender, EventArgs e) => await CreateArchiveAsync(true);

    private async Task CreateArchiveAsync(bool sevenZip)
    {
        if (_busy) return;
        var tempFiles = new List<string>();
        string? outputPath = null;
        try
        {
            var pickedResults = await FilePicker.Default.PickMultipleAsync(new PickOptions
            {
                PickerTitle = sevenZip ? "Select files for a 7Z archive" : "Select files for a ZIP archive"
            });
            var picked = pickedResults?.ToList() ?? [];
            if (picked.Count == 0) return;
            var extension = sevenZip ? ".7z" : ".zip";
            var suggested = Path.GetFileNameWithoutExtension(picked[0].FileName) + extension;
            var outputName = await DisplayPromptAsync(sevenZip ? "Create 7Z archive" : "Create ZIP archive",
                "Choose an archive file name.", "Continue", "Cancel", placeholder: suggested,
                maxLength: 120, keyboard: Keyboard.Text, initialValue: suggested);
            if (string.IsNullOrWhiteSpace(outputName)) return;
            if (!outputName.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) outputName += extension;

            SetBusy(true, sevenZip ? "Creating 7Z archive…" : "Creating ZIP archive…");
            var localFiles = new List<string>();
            foreach (var file in picked)
            {
                var copyPath = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}_{Path.GetFileName(file.FileName)}");
                await using var source = await file.OpenReadAsync();
                await using var destination = File.Create(copyPath);
                await source.CopyToAsync(destination);
                localFiles.Add(copyPath);
                tempFiles.Add(copyPath);
            }

            outputPath = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}_{Path.GetFileName(outputName)}");
            IProgress<(int Percent, string Label)> progress = new Progress<(int Percent, string Label)>(value =>
                MainThread.BeginInvokeOnMainThread(() => UpdateProgress(value.Percent, value.Label)));
            await Task.Run(() => _archiveService.CreateArchive(localFiles, outputPath, sevenZip,
                (percent, label) => progress.Report((percent, label))));

            await using var output = File.OpenRead(outputPath);
            var save = await FileSaver.Default.SaveAsync(Path.GetFileName(outputName), output);
            SetBusy(false, save.IsSuccessful ? $"Created {Path.GetFileName(outputName)}" : "Save cancelled.");
            if (save.IsSuccessful) await DisplayAlert("Archive created", $"Saved to:{Environment.NewLine}{save.FilePath}", "Done");
            else if (save.Exception is not null) await DisplayAlert("Save archive", save.Exception.Message, "Close");
        }
        catch (Exception ex)
        {
            SetBusy(false, "Archive creation failed.");
            await DisplayAlert("Create archive", ex.Message, "Close");
        }
        finally
        {
            foreach (var path in tempFiles.Append(outputPath ?? string.Empty).Where(File.Exists))
            {
                try { File.Delete(path); } catch { /* Cache cleanup is best-effort. */ }
            }
        }
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => ApplyFilter(e.NewTextValue);
    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        VisibleCountLabel.Text = $"{_visibleItems.Count} items · {e.CurrentSelection.Count} selected";

    private void OnSelectAllClicked(object sender, EventArgs e)
    {
        EntriesView.SelectedItems.Clear();
        foreach (var item in _visibleItems) EntriesView.SelectedItems.Add(item);
        VisibleCountLabel.Text = $"{_visibleItems.Count} items · {_visibleItems.Count} selected";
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

    private void SetBusy(bool busy, string status)
    {
        _busy = busy;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            StatusLabel.Text = status;
            TaskProgress.IsVisible = busy;
            if (!busy) { TaskProgress.Progress = 0; ProgressLabel.Text = string.Empty; }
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
            if (current is CryptographicException) return true;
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
        if (lower.EndsWith(".zip")) return "ZIP";
        return Path.GetExtension(name).TrimStart('.').ToUpperInvariant();
    }
}
