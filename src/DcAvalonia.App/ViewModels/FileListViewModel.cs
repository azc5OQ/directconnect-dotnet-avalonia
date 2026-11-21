using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Share;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows the file list of another user as an explorer: a folder tree, and tabs that each browse one folder.
/// </summary>
public sealed class FileListViewModel : PageViewModel
{
    /// <summary>
    /// Constructor that builds the folder tree and opens the root in the first tab.
    /// </summary>
    public FileListViewModel(MainWindowViewModel shell, FileListing listing, String nick, String hubAddress, String cid) : base(shell, nick, "IconFileList", true)
    {
        this._listing = listing;
        this._hubAddress = hubAddress;
        this._cid = cid;
        this.Nick = nick;
        this.Subtitle = $"Files of {nick}";
        foreach (FileListDirectory directory in listing.Root.Directories.OrderBy(child => child.Name, StringComparer.OrdinalIgnoreCase))
        {
            this.Roots.Add(new FileListNodeViewModel(directory));
        }
        String incomplete = listing.ReadError.Length > 0 ? $". The list ends early and shows only what was read before this error: {listing.ReadError}" : String.Empty;
        this.SummaryText = $"{listing.Root.TotalFiles} files in {listing.Root.Directories.Count} shared folders, {ByteSize.Format(listing.Root.TotalSize)}{incomplete}";
        this.OnNewTabCommand = new(this.OnNewTab);
        this.OnCloseActiveTabCommand = new(this.OnCloseActiveTab);
        this.OnNextTabCommand = new(this.OnNextTab);
        this.OnPreviousTabCommand = new(this.OnPreviousTab);
        this.OnReloadCommand = new(this.OnReload);
        this.OnSendMessageCommand = new(this.OnSendMessage);
        this.OnDownloadAllCommand = new(this.OnDownloadAll);
        this.OnCopyNickCommand = new(this.OnCopyNickAsync);
        this.OnOpenNodeInNewTabCommand = new(this.OnOpenNodeInNewTab);
        this.OnDownloadNodeCommand = new(this.OnDownloadNode);
        this.OpenTab(listing.Root, true);
    }

    /// <summary>
    /// Constructor for a user whose file list was requested and has not arrived yet. The page shows no folders, and the sidebar
    /// entry shows the loading animation until the list arrives or the request fails.
    /// </summary>
    public FileListViewModel(MainWindowViewModel shell, String nick, String hubAddress, String cid, QueueItem request)
        : this(shell, new FileListing { Root = new FileListDirectory { Name = String.Empty, }, }, nick, hubAddress, cid)
    {
        this.IsListLoaded = false;
        this.BeginRequest(request);
    }

    /// <summary>
    /// Method that stores a running request for the file list of this user and shows it as loading.
    /// </summary>
    public void BeginRequest(QueueItem request)
    {
        this._request = request;
        this.Status = PageStatus.Connecting;
        this.RequestText = $"Requesting the file list of {this.Nick}.";
        if (!this.IsListLoaded)
        {
            this.SummaryText = "The file list has not arrived yet.";
        }
    }

    /// <summary>
    /// Method that forgets the request, when its list arrived and a new page takes the place of this one.
    /// </summary>
    public void EndRequest()
    {
        this._request = null;
    }

    /// <summary>
    /// Method that tells whether this page belongs to the user: the same hub and the same client ID, or the same nick when there is none.
    /// </summary>
    public bool IsFor(String hubAddress, String nick, String cid)
    {
        bool sameHub = String.Equals(this._hubAddress, hubAddress, StringComparison.OrdinalIgnoreCase);
        bool sameUser = this._cid.Length > 0 && cid.Length > 0 ? this._cid == cid : this.Nick == nick;
        return sameHub && sameUser;
    }

    /// <summary>
    /// Method that sets the status dot and the request text. While a request runs, the text is what the download queue says about it,
    /// and the status becomes Failed when the request failed or was removed from the queue. Without a request the status tells whether
    /// the user is online. The main window calls it every second.
    /// </summary>
    public void RefreshStatus()
    {
        QueueItem? request = this._request;
        if (request == null)
        {
            this.RequestText = String.Empty;
            this.Status = this.FindUser() != null ? PageStatus.Online : PageStatus.Offline;
            return;
        }
        if (request.IsRemoved || request.Status == QueueItemStatus.Failed)
        {
            String reason = request.ErrorMessage.Length > 0 ? request.ErrorMessage : "The request was removed from the download queue.";
            this.RequestText = $"The file list of {this.Nick} did not arrive. {reason} Request the file list again from the menu of this entry.";
            this.Status = PageStatus.Failed;
            if (!this.IsListLoaded)
            {
                this.SummaryText = "The file list did not arrive. The tooltip of the entry under Peers gives the reason.";
            }
            this._request = null;
            this._hasFailed = true;
            return;
        }
        String last = request.Sources.Select(source => source.LastResult).FirstOrDefault(text => text.Length > 0) ?? String.Empty;
        String state = request.Status == QueueItemStatus.Running ? "The list is downloading." : last;
        this.RequestText = $"Requesting the file list of {this.Nick}. {state}".TrimEnd();
        this.Status = PageStatus.Connecting;
    }

    /// <summary>
    /// Method that removes the running request from the download queue when the page is closed before the list arrived.
    /// </summary>
    public override void OnClosed()
    {
        base.OnClosed();
        QueueItem? request = this._request;
        if (request != null && !this.IsListLoaded)
        {
            this.Shell.Client.Queue.Remove(request);
        }
        this._request = null;
    }

    /// <summary>
    /// Method that opens the private chat with this user.
    /// </summary>
    private void OnSendMessage()
    {
        HubViewModel? hubPage = this.Shell.Hubs.FirstOrDefault(page => String.Equals(page.Hub.Address, this._hubAddress, StringComparison.OrdinalIgnoreCase));
        HubUser? user = this.FindUser();
        if (hubPage == null || user == null)
        {
            this.Shell.ShowNotice($"{this.Nick} is not online on a connected hub, so no message can be sent.", true);
            return;
        }
        this.Shell.OpenPrivateChat(hubPage, user, true);
    }

    /// <summary>
    /// Method that finds the user on the hub the list came from, or null when the hub is closed or the user is offline.
    /// </summary>
    private HubUser? FindUser()
    {
        IHub? hub = this.Shell.Client.Hubs.FindHub(this._hubAddress);
        if (hub == null || hub.State != HubState.Connected)
        {
            return null;
        }
        return (this._cid.Length > 0 ? hub.FindUserByCid(this._cid) : null) ?? hub.FindUserByNick(this.Nick);
    }

    /// <summary>
    /// Method that requests the file list of this user again, which gives a list with the files the user shares now.
    /// </summary>
    private void OnReload()
    {
        IHub? hub = this.Shell.Client.Hubs.FindHub(this._hubAddress);
        HubUser? user = hub == null ? null : (this._cid.Length > 0 ? hub.FindUserByCid(this._cid) : null) ?? hub.FindUserByNick(this.Nick);
        if (hub == null || user == null)
        {
            this.Shell.ShowNotice($"{this.Nick} is not online on a connected hub, so the file list cannot be requested again.", true);
            return;
        }
        this.Shell.RequestFileList(hub, user);
    }

    /// <summary>
    /// Method that queues every shared folder of this user for download.
    /// </summary>
    private void OnDownloadAll()
    {
        List<FileListEntryViewModel> folders = this._listing.Root.Directories
            .Select(directory => new FileListEntryViewModel(directory))
            .ToList();
        this.QueueEntries(folders, null);
    }

    /// <summary>
    /// Method that copies the nick of this user to the clipboard.
    /// </summary>
    private async Task OnCopyNickAsync()
    {
        await StorageService.CopyTextAsync(this.Nick);
    }

    /// <summary>
    /// Method that opens the folder selected in the folder tree in a new tab.
    /// </summary>
    private void OnOpenNodeInNewTab()
    {
        FileListNodeViewModel? node = this.SelectedNode;
        if (node != null)
        {
            this.OpenTab(node.Directory, true);
        }
    }

    /// <summary>
    /// Method that queues the folder selected in the folder tree for download.
    /// </summary>
    private void OnDownloadNode()
    {
        FileListNodeViewModel? node = this.SelectedNode;
        if (node != null)
        {
            this.QueueEntries([new FileListEntryViewModel(node.Directory)], null);
        }
    }

    /// <summary>
    /// Method that opens a folder in a new tab placed after the active one.
    /// </summary>
    public void OpenTab(FileListDirectory directory, bool activate)
    {
        FileBrowserTabViewModel tab = new(this, directory, this.DefaultViewMode);
        Int32 index = this._activeTab == null ? this.Tabs.Count : this.Tabs.IndexOf(this._activeTab) + 1;
        this.Tabs.Insert(index, tab);
        this.OnPropertyChanged(nameof(this.HasSeveralTabs));
        if (activate || this._activeTab == null)
        {
            this.ActiveTab = tab;
        }
    }

    /// <summary>
    /// Method that closes a tab. The last tab is not closed, it goes back to the root instead.
    /// </summary>
    public void CloseTab(FileBrowserTabViewModel tab)
    {
        Int32 index = this.Tabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }
        if (this.Tabs.Count == 1)
        {
            tab.Navigate(this._listing.Root);
            return;
        }
        this.Tabs.RemoveAt(index);
        this.OnPropertyChanged(nameof(this.HasSeveralTabs));
        if (tab != this._activeTab)
        {
            return;
        }
        this.ActiveTab = this.Tabs[Math.Min(index, this.Tabs.Count - 1)];
    }

    /// <summary>
    /// Method that follows the folder of the active tab in the folder tree.
    /// </summary>
    public void OnTabNavigated(FileBrowserTabViewModel tab)
    {
        if (tab != this._activeTab)
        {
            return;
        }
        this.SyncTree(tab.Directory);
    }

    /// <summary>
    /// Method that queues files and folders. Folders keep their structure below the target folder.
    /// A null target uses the download folder from the settings.
    /// </summary>
    public void QueueEntries(IReadOnlyList<FileListEntryViewModel> entries, String? targetFolder)
    {
        String baseFolder = targetFolder ?? String.Empty;
        Int32 count = 0;
        try
        {
            foreach (FileListEntryViewModel entry in entries)
            {
                count += this.QueueEntry(entry, baseFolder);
            }
        }
        catch (Exception exception)
        {
            AppLog.Error("Queueing files failed", exception);
            this.ShowNotice($"Queueing failed: {exception.Message}", true);
            return;
        }
        String target = targetFolder == null ? String.Empty : $" to {targetFolder}";
        String what = count == 1 ? "1 file" : $"{count} files";
        if (entries.Count == 1 && !entries[0].IsFolder)
        {
            what = entries[0].Name;
        }
        this.ShowNotice($"Queued {what}{target}.", false);
    }

    /// <summary>
    /// Method that starts a TTH search on a new search page.
    /// </summary>
    public void SearchTth(String tth)
    {
        this.Shell.OpenSearch(tth);
    }

    /// <summary>
    /// Method that shows a short notice at the bottom of the window.
    /// </summary>
    public void ShowNotice(String text, bool isError)
    {
        this.Shell.ShowNotice(text, isError);
    }

    /// <summary>
    /// Method that stores the view mode used for new tabs and new file lists.
    /// </summary>
    public void RememberViewMode(FileViewMode mode)
    {
        this.Shell.Client.Settings.FileListViewMode = mode.ToString();
        this.Shell.Client.SaveSettings();
    }

    /// <summary>
    /// Method that stores the icon size used for new tabs and new file lists. The slider changes the size many times while it is
    /// dragged, so the settings file is written once, 1 second after the last change.
    /// </summary>
    public void RememberIconSize(Int32 percent)
    {
        this.Shell.Client.Settings.FileListIconSize = percent;
        if (this._iconSizeSaveTimer == null)
        {
            this._iconSizeSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1), };
            this._iconSizeSaveTimer.Tick += this.OnIconSizeSaveTimer;
        }
        this._iconSizeSaveTimer.Stop();
        this._iconSizeSaveTimer.Start();
    }

    /// <summary>
    /// Method that writes the settings file after the icon size stopped changing.
    /// </summary>
    private void OnIconSizeSaveTimer(Object? sender, EventArgs args)
    {
        this._iconSizeSaveTimer?.Stop();
        this.Shell.Client.SaveSettings();
    }

    /// <summary>
    /// Method that moves the folder tree to the other side of the content and stores the choice.
    /// </summary>
    public void ToggleTreeSide()
    {
        this.Shell.Client.Settings.FileListTreeOnRight = !this.Shell.Client.Settings.FileListTreeOnRight;
        this.Shell.Client.SaveSettings();
    }

    /// <summary>
    /// Method that queues one file, or all files below one folder. It returns the number of queued files.
    /// </summary>
    private Int32 QueueEntry(FileListEntryViewModel entry, String baseFolder)
    {
        if (entry.File != null)
        {
            this.Shell.Client.Downloads.QueueFile(this._hubAddress, this.Nick, this._cid, entry.File, baseFolder);
            return 1;
        }
        if (entry.Directory == null)
        {
            return 0;
        }
        // Paths are made relative to the parent of the folder, so the folder itself is created in the target.
        String basePath = entry.Directory.Parent?.VirtualPath ?? String.Empty;
        Int32 count = 0;
        foreach (FileListFile file in entry.Directory.EnumerateAllFiles())
        {
            String folderPath = file.Directory.VirtualPath;
            String relative = basePath.Length > 0 && folderPath.StartsWith(basePath, StringComparison.Ordinal) ? folderPath.Substring(basePath.Length).TrimStart('/') : folderPath;
            String relativeFolder = Path.Combine(baseFolder, relative.Replace('/', Path.DirectorySeparatorChar));
            this.Shell.Client.Downloads.QueueFile(this._hubAddress, this.Nick, this._cid, file, relativeFolder);
            count++;
        }
        return count;
    }

    /// <summary>
    /// Method that selects the tree node of a folder and expands its parents. The root has no node.
    /// </summary>
    private void SyncTree(FileListDirectory directory)
    {
        FileListNodeViewModel? node = this.FindNode(directory);
        this._syncingTree = true;
        try
        {
            this.SelectedNode = node;
        }
        finally
        {
            this._syncingTree = false;
        }
    }

    /// <summary>
    /// Method that finds the tree node of a folder by walking down from the shared folder, expanding each parent on the way.
    /// </summary>
    private FileListNodeViewModel? FindNode(FileListDirectory directory)
    {
        List<FileListDirectory> chain = [];
        for (FileListDirectory? current = directory; current?.Parent != null; current = current.Parent)
        {
            chain.Insert(0, current);
        }
        if (chain.Count == 0)
        {
            return null;
        }
        FileListNodeViewModel? node = this.Roots.FirstOrDefault(candidate => candidate.Directory == chain[0]);
        for (Int32 index = 1; index < chain.Count && node != null; index++)
        {
            node.IsExpanded = true;
            FileListDirectory wanted = chain[index];
            node = node.Children.FirstOrDefault(candidate => candidate.Directory == wanted);
        }
        return node;
    }

    /// <summary>
    /// Method that opens the folder of the active tab in a new tab.
    /// </summary>
    private void OnNewTab()
    {
        FileListDirectory directory = this._activeTab?.Directory ?? this._listing.Root;
        this.OpenTab(directory, true);
    }

    /// <summary>
    /// Method that closes the active tab.
    /// </summary>
    private void OnCloseActiveTab()
    {
        if (this._activeTab == null)
        {
            return;
        }
        this.CloseTab(this._activeTab);
    }

    /// <summary>
    /// Method that shows the tab to the right of the active one.
    /// </summary>
    private void OnNextTab()
    {
        this.MoveActiveTab(1);
    }

    /// <summary>
    /// Method that shows the tab to the left of the active one.
    /// </summary>
    private void OnPreviousTab()
    {
        this.MoveActiveTab(-1);
    }

    /// <summary>
    /// Method that moves the active tab by the given offset, wrapping around at the ends.
    /// </summary>
    private void MoveActiveTab(Int32 offset)
    {
        if (this._activeTab == null || this.Tabs.Count < 2)
        {
            return;
        }
        Int32 index = (this.Tabs.IndexOf(this._activeTab) + offset + this.Tabs.Count) % this.Tabs.Count;
        this.ActiveTab = this.Tabs[index];
    }

    /// <summary>
    /// Command to open the current folder in a new tab.
    /// </summary>
    public RelayCommand OnNewTabCommand { get; }

    /// <summary>
    /// Command to open the private chat with this user.
    /// </summary>
    public RelayCommand OnSendMessageCommand { get; }

    /// <summary>
    /// Whether the page shows a file list. False for a page whose list was requested and has not arrived.
    /// </summary>
    public bool IsListLoaded { get; private set; } = true;

    /// <summary>
    /// What the request for the file list is doing, or why it failed. Empty when no request runs and none failed. The text is the
    /// tooltip of the entry under Peers, next to its status dot and loading animation, while it is not empty.
    /// </summary>
    public String RequestText
    {
        get => this._requestText;
        private set
        {
            bool changed = this.SetProperty(ref this._requestText, this._hasFailed && value.Length == 0 ? this._requestText : value);
            if (changed)
            {
                this.StatusToolTip = this._requestText;
            }
        }
    }

    /// <summary>
    /// Command to request the file list of this user again.
    /// </summary>
    public RelayCommand OnReloadCommand { get; }

    /// <summary>
    /// Command to queue every shared folder of this user.
    /// </summary>
    public RelayCommand OnDownloadAllCommand { get; }

    /// <summary>
    /// Command to copy the nick of this user.
    /// </summary>
    public AsyncRelayCommand OnCopyNickCommand { get; }

    /// <summary>
    /// Command to open the folder selected in the tree in a new tab.
    /// </summary>
    public RelayCommand OnOpenNodeInNewTabCommand { get; }

    /// <summary>
    /// Command to queue the folder selected in the tree.
    /// </summary>
    public RelayCommand OnDownloadNodeCommand { get; }

    /// <summary>
    /// Command to close the active tab.
    /// </summary>
    public RelayCommand OnCloseActiveTabCommand { get; }

    /// <summary>
    /// Command to show the next tab.
    /// </summary>
    public RelayCommand OnNextTabCommand { get; }

    /// <summary>
    /// Command to show the previous tab.
    /// </summary>
    public RelayCommand OnPreviousTabCommand { get; }

    /// <summary>
    /// Nick of the user the list belongs to.
    /// </summary>
    public String Nick { get; }

    /// <summary>
    /// Shared folders as the top of the folder tree.
    /// </summary>
    public ObservableCollection<FileListNodeViewModel> Roots { get; } = [];

    /// <summary>
    /// Open tabs.
    /// </summary>
    public ObservableCollection<FileBrowserTabViewModel> Tabs { get; } = [];

    /// <summary>
    /// Whether more than one tab is open.
    /// </summary>
    public bool HasSeveralTabs => this.Tabs.Count > 1;

    /// <summary>
    /// Tab that is shown.
    /// </summary>
    public FileBrowserTabViewModel? ActiveTab
    {
        get => this._activeTab;
        set
        {
            FileBrowserTabViewModel? previous = this._activeTab;
            bool changed = this.SetProperty(ref this._activeTab, value);
            if (!changed)
            {
                return;
            }
            if (previous != null)
            {
                previous.IsActive = false;
            }
            if (value == null)
            {
                return;
            }
            value.IsActive = true;
            this.SyncTree(value.Directory);
        }
    }

    /// <summary>
    /// Whether the folder tree is on the right of the content.
    /// </summary>
    public bool TreeOnRight => this.Shell.Client.Settings.FileListTreeOnRight;

    /// <summary>
    /// View mode for new tabs.
    /// </summary>
    public FileViewMode DefaultViewMode
    {
        get
        {
            FileViewMode mode = FileViewMode.Details;
            bool parsed = Enum.TryParse(this.Shell.Client.Settings.FileListViewMode, out mode);
            return parsed ? mode : FileViewMode.Details;
        }
    }

    /// <summary>
    /// Icon size for new tabs, in percent of the normal size.
    /// </summary>
    public Int32 DefaultIconSize => Math.Clamp(this.Shell.Client.Settings.FileListIconSize, FileBrowserTabViewModel.MinIconSize, FileBrowserTabViewModel.MaxIconSize);

    /// <summary>
    /// Number of files, shared folders and total size of the list. Before the list arrived, whether it is on its way or did not arrive.
    /// </summary>
    public String SummaryText
    {
        get => this._summaryText;
        private set
        {
            if (this.SetProperty(ref this._summaryText, value))
            {
                foreach (FileBrowserTabViewModel tab in this.Tabs)
                {
                    tab.RefreshEmptyText();
                }
            }
        }
    }

    /// <summary>
    /// Client that generated the list.
    /// </summary>
    public String GeneratorText => this._listing.Generator;

    /// <summary>
    /// Folder selected in the tree. Selecting a folder opens it in the active tab.
    /// </summary>
    public FileListNodeViewModel? SelectedNode
    {
        get => this._selectedNode;
        set
        {
            bool changed = this.SetProperty(ref this._selectedNode, value);
            if (!changed || this._syncingTree || value == null)
            {
                return;
            }
            this._activeTab?.Navigate(value.Directory);
        }
    }

    private readonly FileListing _listing;
    private readonly String _hubAddress;
    private readonly String _cid;
    private FileBrowserTabViewModel? _activeTab;
    private FileListNodeViewModel? _selectedNode;
    private bool _syncingTree;
    private QueueItem? _request;
    private String _requestText = String.Empty;
    private String _summaryText = String.Empty;
    private bool _hasFailed;
    private DispatcherTimer? _iconSizeSaveTimer;
}
