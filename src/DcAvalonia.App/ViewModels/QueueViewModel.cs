using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows the download queue and, on a second tab, the files in the download folder.
/// Every delete overwrites the files with random data first, through the wipe dialog.
/// </summary>
public sealed class QueueViewModel : PageViewModel
{
    /// <summary>
    /// Constructor that loads the queue and follows its changes.
    /// </summary>
    public QueueViewModel(MainWindowViewModel shell) : base(shell, "Downloads", "IconDownload", false)
    {
        this.OnRemoveCommand = new(this.OnRemoveAsync);
        this.OnClearCompletedCommand = new(this.OnClearCompleted);
        this.OnOpenFolderCommand = new(this.OnOpenFolder);
        this.OnRetryCommand = new(this.OnRetry);
        this.OnRefreshFilesCommand = new(this.RefreshFiles);
        this.OnDeleteFilesCommand = new(this.OnDeleteFiles);
        this.OnCopyFilesCommand = new(this.OnCopyFilesAsync);
        this.OnWipeAllCommand = new(this.OnWipeAll);
        DownloadQueue queue = shell.Client.Queue;
        foreach (QueueItem item in queue.GetItems())
        {
            this.AddRow(item);
        }
        queue.ItemAdded += (sender, item) => UiDispatcher.Post(() => this.AddRow(item));
        queue.ItemRemoved += (sender, item) => UiDispatcher.Post(() => this.RemoveRow(item));
        queue.ItemChanged += (sender, item) => UiDispatcher.Post(() => this.OnItemChanged(item));
        shell.Client.Downloads.DownloadCompleted += (sender, item) => UiDispatcher.Post(this.RefreshFilesIfShown);
        this.UpdateTitle();
    }

    /// <summary>
    /// Method that refreshes the progress of running items, called once per second.
    /// </summary>
    public void Refresh()
    {
        foreach (QueueItemViewModel row in this.Items)
        {
            if (row.Item.Status != QueueItemStatus.Running)
            {
                continue;
            }
            row.Refresh();
        }
    }

    /// <summary>
    /// Method that reads the files in the download folder again when the page is shown.
    /// </summary>
    public override void OnActivated()
    {
        base.OnActivated();
        this.RefreshFilesIfShown();
    }

    /// <summary>
    /// Method that stores the rows selected on the Queue tab.
    /// </summary>
    public void SetSelectedItems(IEnumerable<QueueItemViewModel> rows)
    {
        this._selectedItems = rows.ToList();
    }

    /// <summary>
    /// Method that stores the files selected on the Downloaded files tab.
    /// </summary>
    public void SetSelectedFiles(IEnumerable<DownloadedFileViewModel> files)
    {
        this._selectedFiles = files.ToList();
    }

    /// <summary>
    /// Method that lists the files in the download folder, newest first.
    /// </summary>
    public void RefreshFiles()
    {
        String folder = this.Shell.Client.Settings.DownloadDirectory;
        try
        {
            this.DownloadedFiles = SecureDelete.ListFiles(folder)
                .Select(path => new DownloadedFileViewModel(path, folder))
                .OrderByDescending(file => file.Modified)
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Listing the download folder {folder} failed: {exception.Message}");
            this.DownloadedFiles = [];
        }
        this._selectedFiles = [];
        Int64 size = this._downloadedFiles.Sum(file => file.Size);
        this.FilesSummaryText = this._downloadedFiles.Count == 0 ? $"No files in {folder}" : $"{this._downloadedFiles.Count} files, {ByteSize.Format(size)}, in {folder}";
    }

    /// <summary>
    /// Method that lists the files again when the Downloaded files tab is shown.
    /// </summary>
    private void RefreshFilesIfShown()
    {
        if (this._selectedViewIndex != 1 || !this.IsSelected)
        {
            return;
        }
        this.RefreshFiles();
    }

    /// <summary>
    /// Method that adds a row for a queue item.
    /// </summary>
    private void AddRow(QueueItem item)
    {
        QueueItemViewModel? existing = this.FindRow(item);
        if (existing != null)
        {
            return;
        }
        this.Items.Add(new QueueItemViewModel(item));
        this.UpdateTitle();
    }

    /// <summary>
    /// Method that removes the row of a queue item.
    /// </summary>
    private void RemoveRow(QueueItem item)
    {
        QueueItemViewModel? row = this.FindRow(item);
        if (row == null)
        {
            return;
        }
        this.Items.Remove(row);
        this.UpdateTitle();
    }

    /// <summary>
    /// Method that refreshes the row of a changed item and the number of open items in the sidebar title,
    /// which changes when a download finishes.
    /// </summary>
    private void OnItemChanged(QueueItem item)
    {
        this.FindRow(item)?.Refresh();
        this.UpdateTitle();
    }

    /// <summary>
    /// Method that finds the row of a queue item.
    /// </summary>
    private QueueItemViewModel? FindRow(QueueItem item)
    {
        return this.Items.FirstOrDefault(row => row.Item == item);
    }

    /// <summary>
    /// Method that shows the number of waiting items in the sidebar title.
    /// </summary>
    private void UpdateTitle()
    {
        Int32 open = this.Items.Count(row => row.Item.Status != QueueItemStatus.Completed);
        this.Title = open > 0 ? $"Downloads ({open})" : "Downloads";
    }

    /// <summary>
    /// Method that returns the queue items of the selected rows, or of the current row when no rows are selected.
    /// </summary>
    private List<QueueItem> GetSelectedQueueItems()
    {
        List<QueueItem> items = this._selectedItems
            .Where(row => this.Items.Contains(row))
            .Select(row => row.Item)
            .ToList();
        if (items.Count == 0 && this.SelectedItem != null)
        {
            items.Add(this.SelectedItem.Item);
        }
        return items;
    }

    /// <summary>
    /// Method that removes the selected items after a confirmation. Running downloads stop, and finished items leave the list.
    /// Partial files of unfinished items are overwritten with random data and deleted through the wipe dialog,
    /// which is then the confirmation. Finished files in the download folder stay.
    /// </summary>
    private async Task OnRemoveAsync()
    {
        List<QueueItem> items = this.GetSelectedQueueItems();
        if (items.Count == 0)
        {
            this.Shell.ShowNotice("Select downloads first.", true);
            return;
        }
        List<FileInfo> partials = items
            .Where(item => item.Status != QueueItemStatus.Completed)
            .Select(item => new FileInfo(item.TempPath))
            .Where(file => file.Exists)
            .ToList();
        String what = items.Count == 1 ? items[0].FileName : $"{items.Count} downloads";
        String text = $"{what} {(items.Count == 1 ? "is" : "are")} removed from the queue{DescribeStates(items)}. Finished files in the download folder stay.";
        if (partials.Count == 0)
        {
            bool confirmed = await this.Shell.ConfirmDialog.AskAsync("Remove from the queue", text, "Remove");
            if (confirmed)
            {
                this.Shell.Client.Queue.RemoveRange(items);
            }
            return;
        }
        Int64 size = partials.Sum(file => file.Length);
        String partialText = partials.Count == 1 ? "1 partial file" : $"{partials.Count} partial files";
        this.Shell.WipeDialog.Open(new WipeRequest
        {
            Title = "Remove from the queue",
            Description = $"{text} {partialText} ({ByteSize.Format(size)}) {(partials.Count == 1 ? "is" : "are")} overwritten with random data and deleted.",
            Files = () => partials
                .Select(file => file.FullName)
                .ToList(),
            BeforeWipe = () => this.Shell.Client.Queue.RemoveRange(items),
            AfterWipe = this.RefreshFilesIfShown,
        });
    }

    /// <summary>
    /// Method that returns how many of the items are running, waiting and finished, for example ": 1 running, 2 waiting".
    /// Running downloads are named first because they stop.
    /// </summary>
    private static String DescribeStates(IReadOnlyCollection<QueueItem> items)
    {
        Int32 running = items.Count(item => item.Status == QueueItemStatus.Running);
        Int32 finished = items.Count(item => item.Status == QueueItemStatus.Completed);
        Int32 waiting = items.Count - running - finished;
        List<String> parts = [];
        if (running > 0)
        {
            parts.Add($"{running} running, which {(running == 1 ? "stops" : "stop")}");
        }
        if (waiting > 0)
        {
            parts.Add($"{waiting} waiting");
        }
        if (finished > 0)
        {
            parts.Add($"{finished} finished");
        }
        return items.Count == 1 && running == 0 ? String.Empty : $": {String.Join(", ", parts)}";
    }

    /// <summary>
    /// Method that removes all finished items from the list. The downloaded files stay.
    /// </summary>
    private void OnClearCompleted()
    {
        this.Shell.Client.Queue.RemoveCompleted();
    }

    /// <summary>
    /// Method that opens the folder of the selected item or file, or the download folder.
    /// </summary>
    private void OnOpenFolder()
    {
        String folder = this.Shell.Client.Settings.DownloadDirectory;
        QueueItemViewModel? row = this.SelectedItem;
        if (this._selectedViewIndex == 0 && row != null)
        {
            folder = Path.GetDirectoryName(row.TargetPath) ?? folder;
        }
        DownloadedFileViewModel? file = this._selectedFiles.FirstOrDefault();
        if (this._selectedViewIndex == 1 && file != null)
        {
            folder = Path.GetDirectoryName(file.FullPath) ?? folder;
        }
        Directory.CreateDirectory(folder);
        StorageService.OpenFolder(folder);
    }

    /// <summary>
    /// Method that puts the selected failed items back to waiting.
    /// </summary>
    private void OnRetry()
    {
        try
        {
            List<QueueItem> failed = this.GetSelectedQueueItems()
                .Where(item => item.Status == QueueItemStatus.Failed)
                .ToList();
            foreach (QueueItem item in failed)
            {
                foreach (QueueSource source in item.Sources)
                {
                    source.LastAttempt = DateTime.MinValue;
                    source.Attempts = 0;
                }
                this.Shell.Client.Queue.SetStatus(item, QueueItemStatus.Waiting, String.Empty);
            }
            if (failed.Count > 0)
            {
                this.Shell.Client.Downloads.TryStartDownloads();
            }
        }
        catch (Exception exception)
        {
            AppLog.Error("Retrying a download failed", exception);
            this.Shell.ShowNotice($"Retrying failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that asks how many random overwrites the selected files get and deletes them.
    /// </summary>
    private void OnDeleteFiles()
    {
        List<DownloadedFileViewModel> files = this._selectedFiles.ToList();
        if (files.Count == 0)
        {
            this.Shell.ShowNotice("Select files first.", true);
            return;
        }
        Int64 size = files.Sum(file => file.Size);
        String what = files.Count == 1 ? files[0].Name : $"{files.Count} files";
        this.Shell.WipeDialog.Open(new WipeRequest
        {
            Title = files.Count == 1 ? "Delete file" : "Delete files",
            Description = $"{what} ({ByteSize.Format(size)}) will be overwritten with random data and deleted.",
            Files = () => files
                .Select(file => file.FullPath)
                .ToList(),
            TidyFolder = this.Shell.Client.Settings.DownloadDirectory,
            AfterWipe = this.RefreshFiles,
        });
    }

    /// <summary>
    /// Method that copies the selected files to a folder the user picks, for example outside the private storage of the app on Android.
    /// </summary>
    private async Task OnCopyFilesAsync()
    {
        List<String> paths = this._selectedFiles
            .Select(file => file.FullPath)
            .ToList();
        if (paths.Count == 0)
        {
            this.Shell.ShowNotice("Select files first.", true);
            return;
        }
        try
        {
            (Int32 Copied, Int32 Failed)? result = await StorageService.CopyFilesToFolderAsync("Copy downloaded files to", paths);
            if (result == null)
            {
                return;
            }
            String copied = result.Value.Copied == 1 ? "1 file" : $"{result.Value.Copied} files";
            String failed = result.Value.Failed > 0 ? $" {result.Value.Failed} could not be copied." : String.Empty;
            this.Shell.ShowNotice($"Copied {copied}.{failed}", result.Value.Failed > 0);
        }
        catch (Exception exception)
        {
            AppLog.Error("Copying downloaded files failed", exception);
            this.Shell.ShowNotice($"Copying failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that offers to wipe everything in the download folder.
    /// </summary>
    private void OnWipeAll()
    {
        this.Shell.OpenWipeDownloadFolder();
    }

    /// <summary>
    /// Command to remove the selected items.
    /// </summary>
    public AsyncRelayCommand OnRemoveCommand { get; }

    /// <summary>
    /// Command to remove finished items.
    /// </summary>
    public RelayCommand OnClearCompletedCommand { get; }

    /// <summary>
    /// Command to open the download folder.
    /// </summary>
    public RelayCommand OnOpenFolderCommand { get; }

    /// <summary>
    /// Command to retry the selected failed item.
    /// </summary>
    public RelayCommand OnRetryCommand { get; }

    /// <summary>
    /// Command to list the files in the download folder again.
    /// </summary>
    public RelayCommand OnRefreshFilesCommand { get; }

    /// <summary>
    /// Command to overwrite and delete the selected files.
    /// </summary>
    public RelayCommand OnDeleteFilesCommand { get; }

    /// <summary>
    /// Command to copy the selected files to another folder.
    /// </summary>
    public AsyncRelayCommand OnCopyFilesCommand { get; }

    /// <summary>
    /// Command to overwrite and delete everything in the download folder.
    /// </summary>
    public RelayCommand OnWipeAllCommand { get; }

    /// <summary>
    /// Names of the two tabs.
    /// </summary>
    public IReadOnlyList<String> ViewNames { get; } = ["Queue", "Downloaded files"];

    /// <summary>
    /// Index of the tab shown: 0 queue, 1 downloaded files.
    /// </summary>
    public Int32 SelectedViewIndex
    {
        get => this._selectedViewIndex;
        set
        {
            bool changed = this.SetProperty(ref this._selectedViewIndex, Math.Max(0, value));
            if (changed)
            {
                this.RefreshFilesIfShown();
            }
        }
    }

    /// <summary>
    /// Queue rows.
    /// </summary>
    public ObservableCollection<QueueItemViewModel> Items { get; } = [];

    /// <summary>
    /// Selected row.
    /// </summary>
    public QueueItemViewModel? SelectedItem
    {
        get => this._selectedItem;
        set => this.SetProperty(ref this._selectedItem, value);
    }

    /// <summary>
    /// Files in the download folder.
    /// </summary>
    public IReadOnlyList<DownloadedFileViewModel> DownloadedFiles
    {
        get => this._downloadedFiles;
        private set => this.SetProperty(ref this._downloadedFiles, value);
    }

    /// <summary>
    /// Number and size of the files in the download folder.
    /// </summary>
    public String FilesSummaryText
    {
        get => this._filesSummaryText;
        private set => this.SetProperty(ref this._filesSummaryText, value);
    }

    private QueueItemViewModel? _selectedItem;
    private Int32 _selectedViewIndex;
    private IReadOnlyList<DownloadedFileViewModel> _downloadedFiles = [];
    private List<DownloadedFileViewModel> _selectedFiles = [];
    private List<QueueItemViewModel> _selectedItems = [];
    private String _filesSummaryText = String.Empty;
}
