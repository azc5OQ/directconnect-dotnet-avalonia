using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows the transfer speed of the last minutes and, when recording is on, the upload history:
/// each request, the files other users took and the users who took them.
/// </summary>
public sealed class UploadHistoryViewModel : PageViewModel
{
    private const Int32 LoadLimit = 5000;

    /// <summary>
    /// Constructor that follows new history entries and the speed timer.
    /// </summary>
    public UploadHistoryViewModel(MainWindowViewModel shell) : base(shell, "Uploads", "IconActivity", false)
    {
        this.OnDeleteHistoryCommand = new(this.OnDeleteHistory);
        this.OnConfirmDeleteCommand = new(this.OnConfirmDelete);
        this.OnCancelDeleteCommand = new(this.OnCancelDelete);
        this.OnOpenSettingsCommand = new(this.OnOpenSettings);
        this.OnCopyIpCommand = new(this.OnCopyIpAsync);
        this.OnCopyNickCommand = new(this.OnCopyNickAsync);
        this.OnCopyPathCommand = new(this.OnCopyPathAsync);
        this.OnOpenLocationCommand = new(this.OnOpenLocation);
        this.OnBlockUserCommand = new(this.OnBlockUser);
        this.OnAllowUserCommand = new(this.OnAllowUser);
        shell.Client.UploadHistory.RecordAdded += (sender, record) => UiDispatcher.Post(() => this.AddRecord(record));
        shell.Client.UploadHistory.Cleared += (sender, args) => UiDispatcher.Post(this.Reload);
        shell.Client.Transfers.Tick += (sender, args) => UiDispatcher.Post(this.UpdateSpeeds);
    }

    /// <summary>
    /// Method that loads the history the first time the page is shown and refreshes the recording state.
    /// </summary>
    public override void OnActivated()
    {
        base.OnActivated();
        if (!this._loaded)
        {
            this.Reload();
        }
        this.OnPropertyChanged(nameof(this.IsRecording));
        this.OnPropertyChanged(nameof(this.RecordingText));
        this.UpdateSpeeds();
    }

    /// <summary>
    /// Method that reads the newest entries from the history file and rebuilds the tables.
    /// </summary>
    private void Reload()
    {
        try
        {
            this._records = this.Shell.Client.UploadHistory.GetRecent(LoadLimit);
            this._lastLoadedId = this._records.Count == 0 ? 0 : this._records.Max(record => record.Id);
        }
        catch (Exception exception)
        {
            AppLog.Error("Reading the upload history failed", exception);
            this._records = [];
            this._lastLoadedId = 0;
            this.Shell.ShowNotice($"The upload history could not be read: {exception.Message}", true);
        }
        this._loaded = true;
        this.RebuildTables();
    }

    /// <summary>
    /// Method that adds a new entry at the top. Entries are only kept in memory after the page has loaded the history.
    /// An entry stored before the page read the file is already in the list, so it is skipped by its row number.
    /// </summary>
    private void AddRecord(UploadRecord record)
    {
        if (!this._loaded || record.Id <= this._lastLoadedId)
        {
            return;
        }
        this._lastLoadedId = record.Id;
        this._records.Insert(0, record);
        if (this._records.Count > LoadLimit)
        {
            this._records.RemoveAt(this._records.Count - 1);
        }
        this.RebuildTables();
    }

    /// <summary>
    /// Method that builds the request, file and user tables from the entries that match the filter.
    /// </summary>
    private void RebuildTables()
    {
        String filter = this._filterText.Trim();
        List<UploadRecord> matching = this._records
            .Where(record => filter.Length == 0 || Matches(record, filter))
            .ToList();
        this.Requests = matching
            .Select(record => new UploadRecordRowViewModel(record))
            .ToList();
        this.Files = matching
            .GroupBy(record => record.LocalPath.Length > 0 ? record.LocalPath : $"{record.Kind}|{record.RequestedPath}", StringComparer.OrdinalIgnoreCase)
            .Select(group => new UploadFileStatViewModel(group.ToList()))
            .OrderByDescending(stat => stat.LastRequest)
            .ToList();
        this.Users = matching
            .GroupBy(record => $"{record.Nick}|{record.HubAddress}", StringComparer.OrdinalIgnoreCase)
            .Select(group => new UploadUserStatViewModel(group.ToList()))
            .OrderByDescending(stat => stat.LastSeen)
            .ToList();
        Int64 sent = matching.Sum(record => record.BytesSent);
        this.SummaryText = this._records.Count == 0 ? "No uploads recorded." : $"{matching.Count} requests from {this.Users.Count} users, {ByteSize.Format(sent)} sent";
    }

    /// <summary>
    /// Method that checks whether an entry contains the filter text in its nick, file, address, client or hub.
    /// </summary>
    private static bool Matches(UploadRecord record, String filter)
    {
        return record.Nick.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || record.FileName.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || record.Ip.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || record.Client.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || record.HubName.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Method that copies the speeds and session totals from the transfer tracker. It does nothing while the page is hidden.
    /// </summary>
    private void UpdateSpeeds()
    {
        if (!this.IsSelected)
        {
            return;
        }
        TransferTracker transfers = this.Shell.Client.Transfers;
        IReadOnlyList<SpeedSample> samples = transfers.GetSpeedHistory();
        this.SpeedSamples = samples;
        this.UploadSpeedText = ByteSize.FormatSpeed(transfers.UploadSpeed);
        this.DownloadSpeedText = ByteSize.FormatSpeed(transfers.DownloadSpeed);
        this.SessionUploadedText = ByteSize.Format(transfers.SessionUploaded);
        this.SessionDownloadedText = ByteSize.Format(transfers.SessionDownloaded);
        Double peakUpload = samples.Count == 0 ? 0 : samples.Max(sample => sample.Upload);
        Double peakDownload = samples.Count == 0 ? 0 : samples.Max(sample => sample.Download);
        this.PeakUploadText = ByteSize.FormatSpeed(peakUpload);
        this.PeakDownloadText = ByteSize.FormatSpeed(peakDownload);
    }

    /// <summary>
    /// Method that asks for confirmation before the history is deleted.
    /// </summary>
    private void OnDeleteHistory()
    {
        this.IsConfirmingDelete = true;
    }

    /// <summary>
    /// Method that deletes the history files.
    /// </summary>
    private void OnConfirmDelete()
    {
        this.IsConfirmingDelete = false;
        this.Shell.DeleteUploadHistory();
    }

    /// <summary>
    /// Method that hides the delete confirmation.
    /// </summary>
    private void OnCancelDelete()
    {
        this.IsConfirmingDelete = false;
    }

    /// <summary>
    /// Method that opens the upload history section of the local client settings.
    /// </summary>
    private void OnOpenSettings()
    {
        this.Shell.OpenLocalSettings(LocalSettingsViewModel.UploadHistorySection);
    }

    /// <summary>
    /// Method that asks how the user of the selected request or user row is blocked.
    /// </summary>
    private void OnBlockUser()
    {
        UploadRecord? record = this.GetSelectedUserRecord();
        if (record == null)
        {
            return;
        }
        this.Shell.OpenBlockDialog(AccessEntries.FromRecord(record));
    }

    /// <summary>
    /// Method that puts the user of the selected request or user row on the allowed list.
    /// </summary>
    private void OnAllowUser()
    {
        UploadRecord? record = this.GetSelectedUserRecord();
        if (record == null)
        {
            return;
        }
        this.Shell.AllowUser(AccessEntries.FromRecord(record));
    }

    /// <summary>
    /// Method that returns the history entry that names the selected user, from the Users tab or the Requests tab.
    /// </summary>
    private UploadRecord? GetSelectedUserRecord()
    {
        return this.SelectedViewIndex == 2 ? this.SelectedUser?.Newest : this.SelectedRequest?.Record;
    }

    /// <summary>
    /// Method that copies the IP address of the selected request or user.
    /// </summary>
    private async Task OnCopyIpAsync()
    {
        String ip = this.SelectedViewIndex == 2 ? this.SelectedUser?.Ip ?? String.Empty : this.SelectedRequest?.Ip ?? String.Empty;
        if (ip.Length == 0)
        {
            return;
        }
        await StorageService.CopyTextAsync(ip);
        this.Shell.ShowNotice($"Copied {ip}.", false);
    }

    /// <summary>
    /// Method that copies the nick of the selected request or user.
    /// </summary>
    private async Task OnCopyNickAsync()
    {
        String nick = this.SelectedViewIndex == 2 ? this.SelectedUser?.Nick ?? String.Empty : this.SelectedRequest?.Nick ?? String.Empty;
        if (nick.Length == 0)
        {
            return;
        }
        await StorageService.CopyTextAsync(nick);
        this.Shell.ShowNotice($"Copied {nick}.", false);
    }

    /// <summary>
    /// Method that copies the local path of the selected request or file.
    /// </summary>
    private async Task OnCopyPathAsync()
    {
        String path = this.GetSelectedLocalPath();
        if (path.Length == 0)
        {
            return;
        }
        await StorageService.CopyTextAsync(path);
        this.Shell.ShowNotice("Path copied.", false);
    }

    /// <summary>
    /// Method that opens the folder that holds the selected file.
    /// </summary>
    private void OnOpenLocation()
    {
        String path = this.GetSelectedLocalPath();
        String? folder = path.Length == 0 ? null : Path.GetDirectoryName(path);
        if (folder == null)
        {
            return;
        }
        StorageService.OpenFolder(folder);
    }

    /// <summary>
    /// Method that returns the local path of the selected request or file, or an empty text.
    /// </summary>
    private String GetSelectedLocalPath()
    {
        if (this.SelectedViewIndex == 1)
        {
            return this.SelectedFile?.LocalPath ?? String.Empty;
        }
        return this.SelectedRequest?.Record.LocalPath ?? String.Empty;
    }

    /// <summary>
    /// Command to ask for confirmation before deleting the history.
    /// </summary>
    public RelayCommand OnDeleteHistoryCommand { get; }

    /// <summary>
    /// Command to delete the history files.
    /// </summary>
    public RelayCommand OnConfirmDeleteCommand { get; }

    /// <summary>
    /// Command to keep the history.
    /// </summary>
    public RelayCommand OnCancelDeleteCommand { get; }

    /// <summary>
    /// Command to open the upload history settings.
    /// </summary>
    public RelayCommand OnOpenSettingsCommand { get; }

    /// <summary>
    /// Command to copy the IP address of the selected row.
    /// </summary>
    public AsyncRelayCommand OnCopyIpCommand { get; }

    /// <summary>
    /// Command to block the user of the selected row.
    /// </summary>
    public RelayCommand OnBlockUserCommand { get; }

    /// <summary>
    /// Command to allow the user of the selected row.
    /// </summary>
    public RelayCommand OnAllowUserCommand { get; }

    /// <summary>
    /// Command to copy the nick of the selected row.
    /// </summary>
    public AsyncRelayCommand OnCopyNickCommand { get; }

    /// <summary>
    /// Command to copy the local path of the selected row.
    /// </summary>
    public AsyncRelayCommand OnCopyPathCommand { get; }

    /// <summary>
    /// Command to open the folder of the selected file.
    /// </summary>
    public RelayCommand OnOpenLocationCommand { get; }

    /// <summary>
    /// Names of the three tables.
    /// </summary>
    public IReadOnlyList<String> ViewNames { get; } = ["Requests", "Files", "Users"];

    /// <summary>
    /// Index of the table shown: 0 requests, 1 files, 2 users.
    /// </summary>
    public Int32 SelectedViewIndex
    {
        get => this._selectedViewIndex;
        set => this.SetProperty(ref this._selectedViewIndex, Math.Max(0, value));
    }

    /// <summary>
    /// Whether uploads are being recorded.
    /// </summary>
    public bool IsRecording => this.Shell.Client.Settings.KeepUploadHistory;

    /// <summary>
    /// Recording state for the banner.
    /// </summary>
    public String RecordingText
    {
        get
        {
            if (!this.IsRecording)
            {
                return "Recording is off. Nothing about other users is stored. Turn it on in Settings.";
            }
            Int32 days = this.Shell.Client.Settings.UploadHistoryDays;
            String kept = days > 0 ? $"kept for {days} days" : "kept until you delete them";
            return $"Recording is on. Entries are {kept}, in {this.Shell.Client.UploadHistory.FilePath}.";
        }
    }

    /// <summary>
    /// Every request, newest first.
    /// </summary>
    public IReadOnlyList<UploadRecordRowViewModel> Requests
    {
        get => this._requests;
        private set => this.SetProperty(ref this._requests, value);
    }

    /// <summary>
    /// Requests grouped by file.
    /// </summary>
    public IReadOnlyList<UploadFileStatViewModel> Files
    {
        get => this._files;
        private set => this.SetProperty(ref this._files, value);
    }

    /// <summary>
    /// Requests grouped by user.
    /// </summary>
    public IReadOnlyList<UploadUserStatViewModel> Users
    {
        get => this._users;
        private set => this.SetProperty(ref this._users, value);
    }

    /// <summary>
    /// Selected request.
    /// </summary>
    public UploadRecordRowViewModel? SelectedRequest
    {
        get => this._selectedRequest;
        set => this.SetProperty(ref this._selectedRequest, value);
    }

    /// <summary>
    /// Selected file.
    /// </summary>
    public UploadFileStatViewModel? SelectedFile
    {
        get => this._selectedFile;
        set => this.SetProperty(ref this._selectedFile, value);
    }

    /// <summary>
    /// Selected user.
    /// </summary>
    public UploadUserStatViewModel? SelectedUser
    {
        get => this._selectedUser;
        set => this.SetProperty(ref this._selectedUser, value);
    }

    /// <summary>
    /// Text that limits the tables to matching nicks, files, addresses, clients and hubs.
    /// </summary>
    public String FilterText
    {
        get => this._filterText;
        set
        {
            bool changed = this.SetProperty(ref this._filterText, value ?? String.Empty);
            if (changed)
            {
                this.RebuildTables();
            }
        }
    }

    /// <summary>
    /// Number of requests, users and bytes sent.
    /// </summary>
    public String SummaryText
    {
        get => this._summaryText;
        private set => this.SetProperty(ref this._summaryText, value);
    }

    /// <summary>
    /// Whether the delete confirmation is shown.
    /// </summary>
    public bool IsConfirmingDelete
    {
        get => this._isConfirmingDelete;
        private set => this.SetProperty(ref this._isConfirmingDelete, value);
    }

    /// <summary>
    /// Speeds of the last ten minutes for the graph.
    /// </summary>
    public IReadOnlyList<SpeedSample> SpeedSamples
    {
        get => this._speedSamples;
        private set => this.SetProperty(ref this._speedSamples, value);
    }

    /// <summary>
    /// Current total upload speed.
    /// </summary>
    public String UploadSpeedText
    {
        get => this._uploadSpeedText;
        private set => this.SetProperty(ref this._uploadSpeedText, value);
    }

    /// <summary>
    /// Current total download speed.
    /// </summary>
    public String DownloadSpeedText
    {
        get => this._downloadSpeedText;
        private set => this.SetProperty(ref this._downloadSpeedText, value);
    }

    /// <summary>
    /// Bytes uploaded since the start.
    /// </summary>
    public String SessionUploadedText
    {
        get => this._sessionUploadedText;
        private set => this.SetProperty(ref this._sessionUploadedText, value);
    }

    /// <summary>
    /// Bytes downloaded since the start.
    /// </summary>
    public String SessionDownloadedText
    {
        get => this._sessionDownloadedText;
        private set => this.SetProperty(ref this._sessionDownloadedText, value);
    }

    /// <summary>
    /// Highest upload speed in the graph.
    /// </summary>
    public String PeakUploadText
    {
        get => this._peakUploadText;
        private set => this.SetProperty(ref this._peakUploadText, value);
    }

    /// <summary>
    /// Highest download speed in the graph.
    /// </summary>
    public String PeakDownloadText
    {
        get => this._peakDownloadText;
        private set => this.SetProperty(ref this._peakDownloadText, value);
    }

    private List<UploadRecord> _records = [];
    private bool _loaded;
    private Int64 _lastLoadedId;
    private Int32 _selectedViewIndex;
    private IReadOnlyList<UploadRecordRowViewModel> _requests = [];
    private IReadOnlyList<UploadFileStatViewModel> _files = [];
    private IReadOnlyList<UploadUserStatViewModel> _users = [];
    private UploadRecordRowViewModel? _selectedRequest;
    private UploadFileStatViewModel? _selectedFile;
    private UploadUserStatViewModel? _selectedUser;
    private String _filterText = String.Empty;
    private String _summaryText = String.Empty;
    private bool _isConfirmingDelete;
    private IReadOnlyList<SpeedSample> _speedSamples = [];
    private String _uploadSpeedText = "0 B/s";
    private String _downloadSpeedText = "0 B/s";
    private String _sessionUploadedText = "0 B";
    private String _sessionDownloadedText = "0 B";
    private String _peakUploadText = "0 B/s";
    private String _peakDownloadText = "0 B/s";
}
