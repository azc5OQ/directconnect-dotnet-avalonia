using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Settings;
using DcAvalonia.Core.Share;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that edits the shared folders and shows the share size and the hashing progress.
/// </summary>
public sealed class ShareViewModel : PageViewModel
{
    /// <summary>
    /// Constructor that loads the shared folders from the settings.
    /// </summary>
    public ShareViewModel(MainWindowViewModel shell) : base(shell, "Share", "IconUpload", false)
    {
        foreach (SharedFolder folder in shell.Client.Settings.SharedFolders)
        {
            this.Folders.Add(folder);
        }
        this.OnAddFolderCommand = new(this.OnAddFolderAsync);
        this.OnRemoveFolderCommand = new(this.OnRemoveFolderAsync);
        this.OnRefreshCommand = new(this.OnRefresh);
        this.OnConfirmShareCommand = new(this.OnConfirmShareAsync);
        this.OnCancelShareCommand = new(this.OnCancelShare);
    }

    /// <summary>
    /// Method that asks for confirmation before the folders are shared. Folders that do not exist or are shared already are skipped.
    /// </summary>
    public void RequestShare(IEnumerable<String> paths)
    {
        foreach (String path in paths)
        {
            bool exists = Directory.Exists(path);
            if (!exists)
            {
                continue;
            }
            bool known = this.Folders.Any(folder => String.Equals(folder.Path, path, StringComparison.OrdinalIgnoreCase))
                || this.PendingFolders.Any(folder => String.Equals(folder.Path, path, StringComparison.OrdinalIgnoreCase));
            if (known)
            {
                continue;
            }
            String warning = ShareSafety.GetWarning(path, this.Shell.Client.DataDirectory);
            this.PendingFolders.Add(new PendingShareFolder(path, warning));
        }
        if (this.PendingFolders.Count == 0)
        {
            return;
        }
        this.OnPropertyChanged(nameof(this.HasPendingWarning));
        this.IsConfirmOpen = true;
    }

    /// <summary>
    /// Method that adds a confirmed folder to the share.
    /// </summary>
    private void AddFolder(String path)
    {
        try
        {
            bool exists = Directory.Exists(path);
            if (!exists)
            {
                return;
            }
            bool known = this.Folders.Any(folder => String.Equals(folder.Path, path, StringComparison.OrdinalIgnoreCase));
            if (known)
            {
                return;
            }
            SharedFolder shared = new()
            {
                Path = path,
                VirtualName = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
            };
            this.Folders.Add(shared);
            AppLog.Info($"Sharing folder {path} as {shared.VirtualName}");
        }
        catch (Exception exception)
        {
            AppLog.Error($"Adding shared folder {path} failed", exception);
            this.Shell.ShowNotice($"Adding the folder failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that refreshes the share totals and the hashing progress, called once per second.
    /// </summary>
    public void Refresh()
    {
        this.ShareText = $"{ByteSize.Format(this.Shell.Client.Share.TotalSize)} in {this.Shell.Client.Share.TotalFiles} hashed files";
        Int32 pending = this.Shell.Client.Hashing.PendingFiles;
        this.IsHashing = pending > 0;
        this.HashProgress = this.Shell.Client.Hashing.CurrentFileProgress * 100;
        String current = this.Shell.Client.Hashing.CurrentFile ?? String.Empty;
        this.HashingText = pending > 0 ? $"Hashing {pending} files ({ByteSize.Format(this.Shell.Client.Hashing.PendingBytes)} left): {Path.GetFileName(current)}" : "All files are hashed.";
    }

    /// <summary>
    /// Method that asks for a folder and adds it to the share.
    /// </summary>
    private async Task OnAddFolderAsync()
    {
        String? path = await StorageService.PickFolderAsync("Add a shared folder");
        if (path == null)
        {
            return;
        }
        if (path.Length == 0)
        {
            this.Shell.ShowNotice(StorageService.NoLocalPathMessage, true);
            return;
        }
        this.RequestShare([path]);
    }

    /// <summary>
    /// Method that shares the confirmed folders and scans them.
    /// </summary>
    private async Task OnConfirmShareAsync()
    {
        List<PendingShareFolder> pending = [.. this.PendingFolders];
        this.PendingFolders.Clear();
        this.IsConfirmOpen = false;
        foreach (PendingShareFolder folder in pending)
        {
            this.AddFolder(folder.Path);
        }
        await this.SaveFoldersAsync();
    }

    /// <summary>
    /// Method that drops the folders waiting for confirmation.
    /// </summary>
    private void OnCancelShare()
    {
        this.PendingFolders.Clear();
        this.IsConfirmOpen = false;
    }

    /// <summary>
    /// Method that removes the selected folder from the share.
    /// </summary>
    private async Task OnRemoveFolderAsync()
    {
        SharedFolder? folder = this.SelectedFolder;
        if (folder == null)
        {
            return;
        }
        this.Folders.Remove(folder);
        await this.SaveFoldersAsync();
    }

    /// <summary>
    /// Method that scans the share again.
    /// </summary>
    private void OnRefresh()
    {
        _ = this.Shell.Client.Share.RefreshAsync(this.Shell.Client.Settings.SharedFolders);
        this.Shell.ShowNotice("Scanning the share.", false);
    }

    /// <summary>
    /// Method that stores the folder list in the settings and scans the share.
    /// </summary>
    private async Task SaveFoldersAsync()
    {
        try
        {
            this.Shell.Client.Settings.SharedFolders = [.. this.Folders];
            await this.Shell.Client.ApplySettingsAsync(false, true);
        }
        catch (Exception exception)
        {
            AppLog.Error("Saving shared folders failed", exception);
            this.Shell.ShowNotice($"Saving failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Command to add a folder.
    /// </summary>
    public AsyncRelayCommand OnAddFolderCommand { get; }

    /// <summary>
    /// Command to remove the selected folder.
    /// </summary>
    public AsyncRelayCommand OnRemoveFolderCommand { get; }

    /// <summary>
    /// Command to scan the share again.
    /// </summary>
    public RelayCommand OnRefreshCommand { get; }

    /// <summary>
    /// Command to share the folders waiting for confirmation.
    /// </summary>
    public AsyncRelayCommand OnConfirmShareCommand { get; }

    /// <summary>
    /// Command to drop the folders waiting for confirmation.
    /// </summary>
    public RelayCommand OnCancelShareCommand { get; }

    /// <summary>
    /// Folders waiting for confirmation.
    /// </summary>
    public ObservableCollection<PendingShareFolder> PendingFolders { get; } = [];

    /// <summary>
    /// Whether a folder waiting for confirmation has a warning.
    /// </summary>
    public bool HasPendingWarning => this.PendingFolders.Any(folder => folder.HasWarning);

    /// <summary>
    /// Whether the confirmation dialog is open.
    /// </summary>
    public bool IsConfirmOpen
    {
        get => this._isConfirmOpen;
        set => this.SetProperty(ref this._isConfirmOpen, value);
    }

    /// <summary>
    /// Shared folders.
    /// </summary>
    public ObservableCollection<SharedFolder> Folders { get; } = [];

    /// <summary>
    /// Selected folder.
    /// </summary>
    public SharedFolder? SelectedFolder
    {
        get => this._selectedFolder;
        set => this.SetProperty(ref this._selectedFolder, value);
    }

    /// <summary>
    /// Share size and file count.
    /// </summary>
    public String ShareText
    {
        get => this._shareText;
        set => this.SetProperty(ref this._shareText, value);
    }

    /// <summary>
    /// Hashing progress text.
    /// </summary>
    public String HashingText
    {
        get => this._hashingText;
        set => this.SetProperty(ref this._hashingText, value);
    }

    /// <summary>
    /// Progress of the file being hashed, from 0 to 100.
    /// </summary>
    public Double HashProgress
    {
        get => this._hashProgress;
        set => this.SetProperty(ref this._hashProgress, value);
    }

    /// <summary>
    /// Whether files wait for hashing.
    /// </summary>
    public bool IsHashing
    {
        get => this._isHashing;
        set => this.SetProperty(ref this._isHashing, value);
    }

    private SharedFolder? _selectedFolder;
    private bool _isConfirmOpen;
    private String _shareText = String.Empty;
    private String _hashingText = String.Empty;
    private Double _hashProgress;
    private bool _isHashing;
}
