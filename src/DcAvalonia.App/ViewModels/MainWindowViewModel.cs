using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Search;
using DcAvalonia.Core.Settings;
using DcAvalonia.Core.Share;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that owns the navigation: the sidebar sections, the selected page, quick connect, notices and the status bar.
/// </summary>
public sealed class MainWindowViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that creates the fixed pages and subscribes to the client events that open new pages.
    /// </summary>
    public MainWindowViewModel(DcClient client)
    {
        this.Client = client;
        this.PublicHubs = new PublicHubsViewModel(this);
        this.FavoriteHubs = new FavoriteHubsViewModel(this);
        this.Queue = new QueueViewModel(this);
        this.Uploads = new UploadHistoryViewModel(this);
        this.Share = new ShareViewModel(this);
        // The settings page shows the sections of both view models, so the one for this computer exists first.
        this.LocalSettings = new LocalSettingsViewModel(this);
        this.Settings = new SettingsViewModel(this);
        this.Transfers = new TransfersViewModel(this);
        this.Log = new LogWindowViewModel(this);
        this.WipeDialog = new WipeDialogViewModel(this);
        this.BlockDialog = new BlockDialogViewModel(this);
        this.InfoDialog = new InfoDialogViewModel();
        this.InputDialog = new InputDialogViewModel();
        this.ConfirmDialog = new ConfirmDialogViewModel();
        this.TopPages = [this.PublicHubs, this.FavoriteHubs];
        this.Help = new HelpViewModel(this);
        this.BottomPages = [this.Queue, this.Uploads, this.Share, this.Settings, this.Help];
        this._isTransfersOpen = client.Settings.TransfersPanelOpen;
        this.OnQuickConnectCommand = new(this.OnQuickConnect);
        this.OnQuickConnectConfirmCommand = new(this.OnQuickConnectConfirm);
        this.OnQuickConnectCancelCommand = new(this.OnQuickConnectCancel);
        this.OnNewSearchCommand = new(this.OnNewSearch);
        this.OnToggleTransfersCommand = new(this.OnToggleTransfers);
        this.OnCloseCurrentPageCommand = new(this.OnCloseCurrentPage);
        this.OnNextPageCommand = new(this.OnNextPage);
        this.OnDismissNoticeCommand = new(this.OnDismissNotice);
        this.OnToggleLogCommand = new(this.OnToggleLog);
        this.OnToggleRearrangeCommand = new(this.OnToggleRearrange);
        this.OnStopRearrangeCommand = new(this.OnStopRearrange);
        this.OnResetLayoutCommand = new(this.OnResetLayout);
        this.OnZoomInCommand = new(this.OnZoomIn);
        this.OnZoomOutCommand = new(this.OnZoomOut);
        this.OnZoomResetCommand = new(this.OnZoomReset);
        this._mainLayoutOrder = ParseLayout(client.Settings.MainLayout);
        client.Hubs.HubOpened += (sender, hub) => UiDispatcher.Post(() => this.AddHubPage(hub));
        client.Downloads.FileListReady += (sender, args) => UiDispatcher.Post(() => _ = this.OpenFileListAsync(args));
        client.Downloads.DownloadCompleted += (sender, item) => UiDispatcher.Post(() => this.ShowNotice($"Download finished: {item.FileName}", false));
        client.Search.ResultReceived += (sender, args) => UiDispatcher.Post(() => this.RouteSearchResult(args));
        this._statusTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, this.OnStatusTimer);
        this._noticeTimer = new DispatcherTimer(TimeSpan.FromSeconds(6), DispatcherPriority.Background, this.OnNoticeTimer);
        this._statusTimer.Start();
        this.Select(this.PublicHubs);
    }

    /// <summary>
    /// Method that starts the client in the background.
    /// </summary>
    public void Start()
    {
        _ = this.StartAsync();
    }

    /// <summary>
    /// Method that saves state and allows up to five seconds for client cleanup when the window closes.
    /// </summary>
    public void Shutdown()
    {
        try
        {
            this._statusTimer.Stop();
            this._noticeTimer.Stop();
            this.SaveState();
            bool completed = this.Client.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(5));
            if (!completed)
            {
                AppLog.Warn("Client cleanup did not finish within five seconds");
            }
        }
        catch (Exception exception)
        {
            AppLog.Error("Shutdown failed", exception);
        }
    }

    /// <summary>
    /// Method that stores settings, the queue and the log options without stopping the client.
    /// Android calls it when the app goes to the background, since the system may end the process there without warning.
    /// </summary>
    public void SaveState()
    {
        try
        {
            this.Client.Settings.TransfersPanelOpen = this.IsTransfersOpen;
            this.Log.SaveOptions();
            this.Client.SaveSettings();
            this.Client.Queue.Save();
        }
        catch (Exception exception)
        {
            AppLog.Error("Saving the state failed", exception);
        }
    }

    /// <summary>
    /// Method that makes a page the selected page.
    /// </summary>
    public void Select(PageViewModel page)
    {
        if (this._selectedPage == page)
        {
            return;
        }
        if (this._selectedPage != null)
        {
            this._selectedPage.IsSelected = false;
        }
        this._selectedPage = page;
        page.IsSelected = true;
        page.OnActivated();
        this.OnPropertyChanged(nameof(this.SelectedPage));
        this.UpdateWindowTitle();
    }

    /// <summary>
    /// Method that asks how a user is recognised and then blocks the user.
    /// </summary>
    public void OpenBlockDialog(AccessEntry candidate)
    {
        this.BlockDialog.Open(candidate);
    }

    /// <summary>
    /// Method that puts a user on the allowed list. A block of the same user ends.
    /// </summary>
    public void AllowUser(AccessEntry entry)
    {
        this.Client.Access.Allow(entry);
        String hint = this.Client.Settings.AllowedUsersOnly ? String.Empty : " The list takes effect when Settings, Access, lets allowed users only browse and download.";
        this.ShowNotice($"{entry.Nick} may browse and download your files.{hint}", false);
    }

    /// <summary>
    /// Method that removes the entry that blocks or allows a user.
    /// </summary>
    public void RemoveAccessEntry(AccessEntry entry)
    {
        this.Client.Access.Remove(entry);
        this.ShowNotice($"{entry.Nick} was removed from the access list.", false);
    }

    /// <summary>
    /// Method that switches between the two access modes and reports stopped uploads.
    /// </summary>
    public void SetAllowedUsersOnly(bool allowedOnly)
    {
        Int32 stopped = this.Client.SetAllowedUsersOnly(allowedOnly);
        this.OnPropertyChanged(nameof(this.IsAllowedUsersOnly));
        foreach (HubViewModel hub in this.Hubs)
        {
            hub.RefreshAccess();
        }
        String stoppedText = stopped switch
        {
            0 => String.Empty,
            1 => " One running upload to a user who is not allowed was stopped.",
            _ => $" {stopped} running uploads to users who are not allowed were stopped.",
        };
        String modeText = allowedOnly ? "Only allowed users can browse and download your files now." : "Everyone except blocked users can browse and download your files now.";
        this.ShowNotice($"{modeText}{stoppedText}", false);
    }

    /// <summary>
    /// Method that offers to overwrite and delete everything in the download folder, and the file lists of browsed users.
    /// </summary>
    public void OpenWipeDownloadFolder()
    {
        String folder = this.Client.Settings.DownloadDirectory;
        List<String> files = SecureDelete.ListFiles(folder);
        Int64 size = files.Sum(path => new FileInfo(path).Length);
        this.WipeDialog.Open(new WipeRequest
        {
            Title = "Wipe the download folder",
            Description = $"All {files.Count} files in {folder} ({ByteSize.Format(size)}), finished and partial, will be overwritten with random data and deleted. Files of running downloads are skipped.",
            Files = () => SecureDelete.ListFiles(folder),
            TidyFolder = folder,
            OffersFileLists = true,
            AfterWipe = this.Queue.RefreshFiles,
        });
    }

    /// <summary>
    /// Method that opens the local client settings at the given section.
    /// </summary>
    public void OpenLocalSettings(Int32 sectionIndex)
    {
        this.Settings.SelectLocalSection(sectionIndex);
        this.Select(this.Settings);
    }

    /// <summary>
    /// Method that deletes the upload history files and reports the result.
    /// </summary>
    public void DeleteUploadHistory()
    {
        try
        {
            this.Client.UploadHistory.Delete();
            this.ShowNotice("Upload history deleted.", false);
        }
        catch (Exception exception)
        {
            AppLog.Error("Deleting the upload history failed", exception);
            this.ShowNotice($"The upload history could not be deleted: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that closes a page and selects a neighbor.
    /// </summary>
    public void ClosePage(PageViewModel page)
    {
        if (!page.CanClose)
        {
            return;
        }
        List<PageViewModel> ordered = this.GetAllPages();
        Int32 index = ordered.IndexOf(page);
        if (page is HubViewModel hubPage)
        {
            this.Hubs.Remove(hubPage);
            _ = this.Client.Hubs.CloseAsync(hubPage.Hub);
        }
        if (page is PrivateChatViewModel chatPage)
        {
            this.Messages.Remove(chatPage);
        }
        if (page is SearchViewModel searchPage)
        {
            this.Searches.Remove(searchPage);
        }
        if (page is FileListViewModel fileListPage)
        {
            this.FileLists.Remove(fileListPage);
        }
        page.OnClosed();
        this.RaiseSectionVisibility();
        if (this._selectedPage != page)
        {
            return;
        }
        List<PageViewModel> remaining = this.GetAllPages();
        Int32 nextIndex = Math.Clamp(index - 1, 0, remaining.Count - 1);
        this._selectedPage = null;
        this.Select(remaining[nextIndex]);
    }

    /// <summary>
    /// Method that opens a hub or selects it when it is already open.
    /// </summary>
    public void OpenHub(String address)
    {
        try
        {
            IHub hub = this.Client.OpenHub(address);
            HubViewModel page = this.AddHubPage(hub);
            this.Select(page);
        }
        catch (ArgumentException exception)
        {
            this.ShowNotice(exception.Message, true);
        }
    }

    /// <summary>
    /// Method that opens the private chat with a user, or returns the open one.
    /// </summary>
    public PrivateChatViewModel OpenPrivateChat(HubViewModel hubPage, HubUser user, bool select)
    {
        String key = PrivateChatViewModel.MakeKey(hubPage.Hub, user);
        PrivateChatViewModel? page = this.Messages.FirstOrDefault(candidate => candidate.Key == key);
        if (page == null)
        {
            page = new PrivateChatViewModel(this, hubPage, user);
            this.Messages.Add(page);
            this.RaiseSectionVisibility();
        }
        if (select)
        {
            this.Select(page);
        }
        return page;
    }

    /// <summary>
    /// Method that adds an incoming private message to its chat page.
    /// </summary>
    public void ReceivePrivateMessage(HubViewModel hubPage, PrivateMessageEventArgs args)
    {
        PrivateChatViewModel page = this.OpenPrivateChat(hubPage, args.OtherUser, false);
        page.AddMessage(args.Message);
    }

    /// <summary>
    /// Method that queues the file list of a user. The list opens as a page when it arrives.
    /// </summary>
    public void RequestFileList(IHub hub, HubUser user)
    {
        try
        {
            QueueItem request = this.Client.Downloads.QueueFileList(hub, user);
            // The user gets an entry under PEERS at once, with the loading animation. An entry that exists already shows it too.
            FileListViewModel? page = this.FileLists.FirstOrDefault(candidate => candidate.IsFor(hub.Address, user.Nick, user.Cid));
            if (page != null)
            {
                page.BeginRequest(request);
                return;
            }
            page = new FileListViewModel(this, user.Nick, hub.Address, user.Cid, request);
            this.FileLists.Add(page);
            this.RaiseSectionVisibility();
            this.Select(page);
        }
        catch (Exception exception)
        {
            AppLog.Error("Queueing a file list failed", exception);
            this.ShowNotice($"The file list could not be queued: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that opens a new search page, optionally starting a search right away.
    /// </summary>
    public SearchViewModel OpenSearch(String text)
    {
        SearchViewModel page = new(this);
        this.Searches.Add(page);
        this.RaiseSectionVisibility();
        this.Select(page);
        if (text.Length > 0)
        {
            page.QueryText = text;
            page.OnSearchCommand.Execute(null);
        }
        return page;
    }

    /// <summary>
    /// Method that opens a link: a hub address opens the hub, a magnet link with a TTH starts a search for the file.
    /// </summary>
    public void OpenLink(String text)
    {
        DcLink? link = DcLink.Parse(text);
        if (link == null)
        {
            this.ShowNotice("This is not a hub address or a magnet link with a TTH.", true);
            return;
        }
        if (!this.Client.Settings.AcceptLinks)
        {
            this.ShowNotice("Opening links is turned off in Settings, Connection.", true);
            return;
        }
        if (link.Kind == DcLinkKind.Hub)
        {
            this.OpenHub(link.HubAddress);
            return;
        }
        this.OpenSearch(link.Magnet!.Tth);
    }

    /// <summary>
    /// Method that shows a short message at the bottom of the window.
    /// </summary>
    public void ShowNotice(String text, bool isError)
    {
        this.NoticeText = text;
        this.IsNoticeError = isError;
        this.IsNoticeVisible = true;
        this._noticeTimer.Stop();
        this._noticeTimer.Start();
    }

    /// <summary>
    /// Method that swaps two main areas and stores the new order.
    /// </summary>
    public void SwapMainAreas(String first, String second)
    {
        List<String> order = [.. this._mainLayoutOrder];
        Int32 firstIndex = order.IndexOf(first);
        Int32 secondIndex = order.IndexOf(second);
        if (firstIndex < 0 || secondIndex < 0 || firstIndex == secondIndex)
        {
            return;
        }
        order[firstIndex] = second;
        order[secondIndex] = first;
        this._mainLayoutOrder = order;
        this.Client.Settings.MainLayout = String.Join(',', order);
        this.Client.SaveSettings();
        this.OnPropertyChanged(nameof(this.MainLayoutOrder));
    }

    /// <summary>
    /// Method that stores the window bounds and the slot sizes.
    /// </summary>
    public void SaveWindowState(Double x, Double y, Double width, Double height, bool isMaximized, Double sidebarWidth, Double bottomHeight)
    {
        AppSettings settings = this.Client.Settings;
        settings.WindowMaximized = isMaximized;
        settings.SidebarWidth = sidebarWidth;
        settings.BottomPanelHeight = bottomHeight;
        if (!isMaximized)
        {
            settings.WindowX = x;
            settings.WindowY = y;
            settings.WindowWidth = width;
            settings.WindowHeight = height;
        }
        this.Client.SaveSettings();
    }

    /// <summary>
    /// Method that reads a stored layout order. An order without all three areas gives the default.
    /// </summary>
    private static List<String> ParseLayout(String text)
    {
        List<String> order = text
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        List<String> expected = ["Navigation", "Pages", "Transfers"];
        bool isComplete = order.Count == 3 && expected.All(order.Contains);
        return isComplete ? order : expected;
    }

    /// <summary>
    /// Method that shows the selected page in the window title.
    /// </summary>
    private void UpdateWindowTitle()
    {
        String page = this._selectedPage?.Title ?? String.Empty;
        this.WindowTitle = page.Length > 0 ? $"{page} · {DcClient.ApplicationName}" : DcClient.ApplicationName;
    }

    /// <summary>
    /// Method that turns rearrange mode on or off.
    /// </summary>
    private void OnToggleRearrange()
    {
        this.IsRearranging = !this.IsRearranging;
    }

    /// <summary>
    /// Method that makes the whole interface larger by five percent.
    /// </summary>
    private void OnZoomIn()
    {
        this.SetUiScale(this.Client.Settings.UiScale + 0.05);
    }

    /// <summary>
    /// Method that makes the whole interface smaller by five percent.
    /// </summary>
    private void OnZoomOut()
    {
        this.SetUiScale(this.Client.Settings.UiScale - 0.05);
    }

    /// <summary>
    /// Method that sets the interface back to its normal size.
    /// </summary>
    private void OnZoomReset()
    {
        this.SetUiScale(1);
    }

    /// <summary>
    /// Method that applies and stores an interface size from 75 to 200 percent.
    /// </summary>
    private void SetUiScale(Double scale)
    {
        Double rounded = Math.Round(Math.Clamp(scale, 0.5, 2), 2);
        this.Client.Settings.UiScale = rounded;
        ThemeService.Apply(this.Client.Settings);
        this.Client.SaveSettings();
        this.ShowNotice($"Interface size {rounded * 100:0} %", false);
    }

    /// <summary>
    /// Method that turns rearrange mode off.
    /// </summary>
    private void OnStopRearrange()
    {
        this.IsRearranging = false;
    }

    /// <summary>
    /// Method that puts all areas back to the default layout.
    /// </summary>
    private void OnResetLayout()
    {
        AppSettings settings = this.Client.Settings;
        settings.MainLayout = AppSettings.DefaultMainLayout;
        settings.HubUsersOnLeft = false;
        settings.FileListTreeOnRight = false;
        this.Client.SaveSettings();
        this._mainLayoutOrder = ParseLayout(settings.MainLayout);
        this.OnPropertyChanged(nameof(this.MainLayoutOrder));
        LayoutService.RaiseLayoutReset();
    }

    /// <summary>
    /// Method that starts the client and reports a failure as a notice.
    /// </summary>
    private async Task StartAsync()
    {
        try
        {
            await this.Client.StartAsync();
            await this.PublicHubs.LoadIfEmptyAsync();
        }
        catch (Exception exception)
        {
            AppLog.Error("Starting the client failed", exception);
            this.ShowNotice($"Starting failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that returns the page for a hub, creating it when the hub was just opened.
    /// </summary>
    private HubViewModel AddHubPage(IHub hub)
    {
        HubViewModel? existing = this.Hubs.FirstOrDefault(page => page.Hub == hub);
        if (existing != null)
        {
            return existing;
        }
        HubViewModel created = new(this, hub);
        this.Hubs.Add(created);
        this.RaiseSectionVisibility();
        return created;
    }

    /// <summary>
    /// Method that opens a downloaded file list as a page.
    /// </summary>
    private async Task OpenFileListAsync(FileListReadyEventArgs args)
    {
        try
        {
            // Unpacking and reading a large list takes seconds. It runs on a worker thread, so the window stays usable meanwhile.
            this.ShowNotice($"Reading the file list of {args.Nick}.", false);
            this.ReadingFileLists++;
            FileListing listing;
            try
            {
                listing = await Task.Run(() => FileListParser.ParseFile(args.Path));
            }
            finally
            {
                this.ReadingFileLists--;
            }
            FileListViewModel page = new(this, listing, args.Nick, args.HubAddress, args.Cid);
            page.RefreshStatus();
            // The page takes the place of the entry that was added when the list was requested. It is selected when that entry is selected,
            // so a list that arrives later does not move the user away from another page.
            FileListViewModel? waiting = this.FileLists.FirstOrDefault(candidate => candidate.IsFor(args.HubAddress, args.Nick, args.Cid));
            if (waiting != null)
            {
                bool wasSelected = this._selectedPage == waiting;
                waiting.EndRequest();
                this.FileLists[this.FileLists.IndexOf(waiting)] = page;
                waiting.OnClosed();
                if (wasSelected)
                {
                    this._selectedPage = null;
                    this.Select(page);
                }
                else
                {
                    this.ShowNotice($"The file list of {args.Nick} arrived.", false);
                }
                return;
            }
            this.FileLists.Add(page);
            this.RaiseSectionVisibility();
            this.Select(page);
        }
        catch (Exception exception)
        {
            AppLog.Error($"Opening file list {args.Path} failed", exception);
            this.ShowNotice($"The file list of {args.Nick} could not be read: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that gives a search result to the search page it belongs to.
    /// </summary>
    private void RouteSearchResult(SearchResultEventArgs args)
    {
        SearchViewModel? page = this.Searches.FirstOrDefault(candidate => candidate.Query == args.Query);
        page?.AddResult(args.Result);
    }

    /// <summary>
    /// Method that returns all sidebar pages in display order.
    /// </summary>
    private List<PageViewModel> GetAllPages()
    {
        List<PageViewModel> pages = [];
        pages.AddRange(this.TopPages);
        pages.AddRange(this.Hubs);
        pages.AddRange(this.Messages);
        pages.AddRange(this.Searches);
        pages.AddRange(this.FileLists);
        pages.AddRange(this.BottomPages);
        return pages;
    }

    /// <summary>
    /// Method that updates the visibility of the sidebar section headers.
    /// </summary>
    private void RaiseSectionVisibility()
    {
        this.OnPropertyChanged(nameof(this.HasHubs));
        this.OnPropertyChanged(nameof(this.HasMessages));
        this.OnPropertyChanged(nameof(this.HasSearches));
        this.OnPropertyChanged(nameof(this.HasFileLists));
    }

    /// <summary>
    /// Method that opens the quick connect box.
    /// </summary>
    private void OnQuickConnect()
    {
        this.QuickConnectAddress = String.Empty;
        this.IsQuickConnectOpen = true;
    }

    /// <summary>
    /// Method that connects to the address typed in the quick connect box.
    /// </summary>
    private void OnQuickConnectConfirm()
    {
        String address = this.QuickConnectAddress.Trim();
        if (address.Length == 0)
        {
            return;
        }
        this.IsQuickConnectOpen = false;
        this.OpenHub(address);
    }

    /// <summary>
    /// Method that closes the quick connect box.
    /// </summary>
    private void OnQuickConnectCancel()
    {
        this.IsQuickConnectOpen = false;
    }

    /// <summary>
    /// Method that opens an empty search page.
    /// </summary>
    private void OnNewSearch()
    {
        this.OpenSearch(String.Empty);
    }

    /// <summary>
    /// Method that shows or hides the transfers panel.
    /// </summary>
    private void OnToggleTransfers()
    {
        this.IsTransfersOpen = !this.IsTransfersOpen;
    }

    /// <summary>
    /// Method that closes the selected page when it can be closed.
    /// </summary>
    private void OnCloseCurrentPage()
    {
        if (this._selectedPage == null)
        {
            return;
        }
        this.ClosePage(this._selectedPage);
    }

    /// <summary>
    /// Method that selects the next page in the sidebar order.
    /// </summary>
    private void OnNextPage()
    {
        List<PageViewModel> pages = this.GetAllPages();
        if (this._selectedPage == null || pages.Count == 0)
        {
            return;
        }
        Int32 index = pages.IndexOf(this._selectedPage);
        this.Select(pages[(index + 1) % pages.Count]);
    }

    /// <summary>
    /// Method that opens or closes the log window.
    /// </summary>
    private void OnToggleLog()
    {
        this.IsLogOpen = !this.IsLogOpen;
    }

    /// <summary>
    /// Method that hides the notice.
    /// </summary>
    private void OnDismissNotice()
    {
        this.IsNoticeVisible = false;
    }

    /// <summary>
    /// Method that hides the notice after its display time.
    /// </summary>
    private void OnNoticeTimer(Object? sender, EventArgs args)
    {
        this._noticeTimer.Stop();
        this.IsNoticeVisible = false;
    }

    /// <summary>
    /// Method that refreshes the status bar once per second.
    /// </summary>
    private void OnStatusTimer(Object? sender, EventArgs args)
    {
        ShareManager share = this.Client.Share;
        this.ShareText = $"Shared {ByteSize.Format(share.TotalSize)} in {share.TotalFiles} files";
        Int32 pendingFiles = this.Client.Hashing.PendingFiles;
        this.IsHashing = pendingFiles > 0 || share.IsRefreshing;
        String hashSpeed = ByteSize.FormatSpeed(this.Client.Hashing.BytesPerSecond);
        this.HashingText = share.IsRefreshing ? "Scanning share" : $"Hashing {pendingFiles} files, {ByteSize.Format(this.Client.Hashing.PendingBytes)} left, {hashSpeed}";
        this.DownloadSpeedText = ByteSize.FormatSpeed(this.Client.Transfers.DownloadSpeed);
        this.UploadSpeedText = ByteSize.FormatSpeed(this.Client.Transfers.UploadSpeed);
        bool isActive = this.Client.Mode == ConnectionMode.Active;
        bool isAutomatic = this.Client.Settings.ConnectionMode == ConnectionMode.Automatic;
        String ports = $"TCP {this.Client.TcpPort}, UDP {this.Client.UdpPort}";
        if (isAutomatic)
        {
            this.ModeText = isActive ? $"Active, ports opened by the router, {ports}" : "Passive, the router did not open the ports";
        }
        else
        {
            this.ModeText = isActive ? $"Active, {ports}" : "Passive";
        }
        this.Transfers.Refresh();
        this.Queue.Refresh();
        foreach (FileListViewModel fileList in this.FileLists)
        {
            fileList.RefreshStatus();
        }
        this.Share.Refresh();
        this.UpdateWindowTitle();
    }

    /// <summary>
    /// Command to open the quick connect box.
    /// </summary>
    public RelayCommand OnQuickConnectCommand { get; }

    /// <summary>
    /// Command to connect to the typed address.
    /// </summary>
    public RelayCommand OnQuickConnectConfirmCommand { get; }

    /// <summary>
    /// Command to close the quick connect box.
    /// </summary>
    public RelayCommand OnQuickConnectCancelCommand { get; }

    /// <summary>
    /// Command to open a new search page.
    /// </summary>
    public RelayCommand OnNewSearchCommand { get; }

    /// <summary>
    /// Command to show or hide the transfers panel.
    /// </summary>
    public RelayCommand OnToggleTransfersCommand { get; }

    /// <summary>
    /// Command to close the selected page.
    /// </summary>
    public RelayCommand OnCloseCurrentPageCommand { get; }

    /// <summary>
    /// Command to select the next page.
    /// </summary>
    public RelayCommand OnNextPageCommand { get; }

    /// <summary>
    /// Command to hide the notice.
    /// </summary>
    public RelayCommand OnDismissNoticeCommand { get; }

    /// <summary>
    /// Command to open or close the log window.
    /// </summary>
    public RelayCommand OnToggleLogCommand { get; }

    /// <summary>
    /// Command to turn rearrange mode on or off.
    /// </summary>
    public RelayCommand OnToggleRearrangeCommand { get; }

    /// <summary>
    /// Command to turn rearrange mode off.
    /// </summary>
    public RelayCommand OnStopRearrangeCommand { get; }

    /// <summary>
    /// Command to restore the default layout.
    /// </summary>
    public RelayCommand OnResetLayoutCommand { get; }

    /// <summary>
    /// Command to make the interface larger.
    /// </summary>
    public RelayCommand OnZoomInCommand { get; }

    /// <summary>
    /// Command to make the interface smaller.
    /// </summary>
    public RelayCommand OnZoomOutCommand { get; }

    /// <summary>
    /// Command to set the interface to its normal size.
    /// </summary>
    public RelayCommand OnZoomResetCommand { get; }

    /// <summary>
    /// Order of the main areas in the left, top and bottom slots.
    /// </summary>
    public IReadOnlyList<String> MainLayoutOrder => this._mainLayoutOrder;

    /// <summary>
    /// Whether rearrange mode is on.
    /// </summary>
    public bool IsRearranging
    {
        get => this._isRearranging;
        set
        {
            bool changed = this.SetProperty(ref this._isRearranging, value);
            if (changed)
            {
                LayoutService.SetRearranging(value);
            }
        }
    }

    /// <summary>
    /// Window title: the selected page and the application name.
    /// </summary>
    public String WindowTitle
    {
        get => this._windowTitle;
        set => this.SetProperty(ref this._windowTitle, value);
    }

    /// <summary>
    /// Stored width of the left slot.
    /// </summary>
    public Double SidebarWidth => this.Client.Settings.SidebarWidth;

    /// <summary>
    /// Stored height of the bottom slot.
    /// </summary>
    public Double BottomPanelHeight => this.Client.Settings.BottomPanelHeight;

    /// <summary>
    /// Stored left edge of the window.
    /// </summary>
    public Double WindowX => this.Client.Settings.WindowX;

    /// <summary>
    /// Stored top edge of the window.
    /// </summary>
    public Double WindowY => this.Client.Settings.WindowY;

    /// <summary>
    /// Stored window width.
    /// </summary>
    public Double WindowWidth => this.Client.Settings.WindowWidth;

    /// <summary>
    /// Stored window height.
    /// </summary>
    public Double WindowHeight => this.Client.Settings.WindowHeight;

    /// <summary>
    /// Whether the window was maximized.
    /// </summary>
    public bool WindowMaximized => this.Client.Settings.WindowMaximized;

    /// <summary>
    /// Log window.
    /// </summary>
    public LogWindowViewModel Log { get; }

    /// <summary>
    /// Whether the log window is open.
    /// </summary>
    public bool IsLogOpen
    {
        get => this._isLogOpen;
        set
        {
            bool changed = this.SetProperty(ref this._isLogOpen, value);
            if (!changed)
            {
                return;
            }
            this.OnPropertyChanged(nameof(this.ShowLogOverlay));
            if (value)
            {
                this.HasUnseenErrors = false;
            }
        }
    }

    /// <summary>
    /// Whether the interface runs in one view without windows, as on Android. The log then opens as a panel inside the view.
    /// </summary>
    public bool IsSingleView
    {
        get => this._isSingleView;
        set
        {
            bool changed = this.SetProperty(ref this._isSingleView, value);
            if (changed)
            {
                this.OnPropertyChanged(nameof(this.ShowLogOverlay));
            }
        }
    }

    /// <summary>
    /// Whether the log panel inside the view is shown.
    /// </summary>
    public bool ShowLogOverlay => this._isSingleView && this._isLogOpen;

    /// <summary>
    /// Whether an error was logged while the log window was closed.
    /// </summary>
    public bool HasUnseenErrors
    {
        get => this._hasUnseenErrors;
        set => this.SetProperty(ref this._hasUnseenErrors, value);
    }

    /// <summary>
    /// The client core.
    /// </summary>
    public DcClient Client { get; }

    /// <summary>
    /// Explore page with the public hub lists.
    /// </summary>
    public PublicHubsViewModel PublicHubs { get; }

    /// <summary>
    /// Favorite hubs page.
    /// </summary>
    public FavoriteHubsViewModel FavoriteHubs { get; }

    /// <summary>
    /// Download queue page.
    /// </summary>
    public QueueViewModel Queue { get; }

    /// <summary>
    /// Upload history and transfer speed page.
    /// </summary>
    public UploadHistoryViewModel Uploads { get; }

    /// <summary>
    /// Share page.
    /// </summary>
    public ShareViewModel Share { get; }

    /// <summary>
    /// Settings page.
    /// </summary>
    public SettingsViewModel Settings { get; }

    /// <summary>
    /// Settings page.
    /// </summary>
    public LocalSettingsViewModel LocalSettings { get; }

    /// <summary>
    /// Dialog that shows the details of a hub or of a user.
    /// </summary>
    public InfoDialogViewModel InfoDialog { get; }

    /// <summary>
    /// Dialog that asks for one line of text, used by hub commands.
    /// </summary>
    public InputDialogViewModel InputDialog { get; }

    /// <summary>
    /// Dialog that asks the user to confirm an action.
    /// </summary>
    public ConfirmDialogViewModel ConfirmDialog { get; }

    /// <summary>
    /// Help page.
    /// </summary>
    public HelpViewModel Help { get; }

    /// <summary>
    /// Dialog that overwrites files with random data before deleting them.
    /// </summary>
    public WipeDialogViewModel WipeDialog { get; }

    /// <summary>
    /// Dialog that asks how a user is blocked.
    /// </summary>
    public BlockDialogViewModel BlockDialog { get; }

    /// <summary>
    /// Whether only allowed users may browse and download.
    /// </summary>
    public bool IsAllowedUsersOnly => this.Client.Settings.AllowedUsersOnly;

    /// <summary>
    /// Transfers panel.
    /// </summary>
    public TransfersViewModel Transfers { get; }

    /// <summary>
    /// Pages above the hub list in the sidebar.
    /// </summary>
    public ObservableCollection<PageViewModel> TopPages { get; }

    /// <summary>
    /// Open hubs.
    /// </summary>
    public ObservableCollection<HubViewModel> Hubs { get; } = [];

    /// <summary>
    /// Open private chats.
    /// </summary>
    public ObservableCollection<PrivateChatViewModel> Messages { get; } = [];

    /// <summary>
    /// Open searches.
    /// </summary>
    public ObservableCollection<SearchViewModel> Searches { get; } = [];

    /// <summary>
    /// Open file lists.
    /// </summary>
    public ObservableCollection<FileListViewModel> FileLists { get; } = [];

    /// <summary>
    /// Pages at the bottom of the sidebar.
    /// </summary>
    public ObservableCollection<PageViewModel> BottomPages { get; }

    /// <summary>
    /// Whether the hubs section has entries.
    /// </summary>
    public bool HasHubs => this.Hubs.Count > 0;

    /// <summary>
    /// Whether the messages section has entries.
    /// </summary>
    public bool HasMessages => this.Messages.Count > 0;

    /// <summary>
    /// Whether the searches section has entries.
    /// </summary>
    public bool HasSearches => this.Searches.Count > 0;

    /// <summary>
    /// Whether the file lists section has entries.
    /// </summary>
    public bool HasFileLists => this.FileLists.Count > 0;

    /// <summary>
    /// Page shown in the content area.
    /// </summary>
    public PageViewModel? SelectedPage => this._selectedPage;

    /// <summary>
    /// Whether the quick connect box is open.
    /// </summary>
    public bool IsQuickConnectOpen
    {
        get => this._isQuickConnectOpen;
        set => this.SetProperty(ref this._isQuickConnectOpen, value);
    }

    /// <summary>
    /// Address typed in the quick connect box.
    /// </summary>
    public String QuickConnectAddress
    {
        get => this._quickConnectAddress;
        set => this.SetProperty(ref this._quickConnectAddress, value);
    }

    /// <summary>
    /// Whether the transfers panel is open.
    /// </summary>
    public bool IsTransfersOpen
    {
        get => this._isTransfersOpen;
        set => this.SetProperty(ref this._isTransfersOpen, value);
    }

    /// <summary>
    /// Share summary in the status bar.
    /// </summary>
    public String ShareText
    {
        get => this._shareText;
        set => this.SetProperty(ref this._shareText, value);
    }

    /// <summary>
    /// Hashing progress in the status bar.
    /// </summary>
    public String HashingText
    {
        get => this._hashingText;
        set => this.SetProperty(ref this._hashingText, value);
    }

    /// <summary>
    /// Whether hashing or scanning runs.
    /// </summary>
    public bool IsHashing
    {
        get => this._isHashing;
        set => this.SetProperty(ref this._isHashing, value);
    }

    /// <summary>
    /// Total download speed.
    /// </summary>
    public String DownloadSpeedText
    {
        get => this._downloadSpeedText;
        set => this.SetProperty(ref this._downloadSpeedText, value);
    }

    /// <summary>
    /// Total upload speed.
    /// </summary>
    public String UploadSpeedText
    {
        get => this._uploadSpeedText;
        set => this.SetProperty(ref this._uploadSpeedText, value);
    }

    /// <summary>
    /// Number of file lists that are being unpacked and read now. The window shows a moving bar at its top edge while it is above zero.
    /// </summary>
    public Int32 ReadingFileLists
    {
        get => this._readingFileLists;
        private set
        {
            bool changed = this.SetProperty(ref this._readingFileLists, value);
            if (changed)
            {
                this.OnPropertyChanged(nameof(this.IsReadingFileList));
            }
        }
    }

    /// <summary>
    /// Whether a file list is being unpacked and read now.
    /// </summary>
    public bool IsReadingFileList => this._readingFileLists > 0;

    /// <summary>
    /// Connection mode and ports.
    /// </summary>
    public String ModeText
    {
        get => this._modeText;
        set => this.SetProperty(ref this._modeText, value);
    }

    /// <summary>
    /// Text of the notice.
    /// </summary>
    public String NoticeText
    {
        get => this._noticeText;
        set => this.SetProperty(ref this._noticeText, value);
    }

    /// <summary>
    /// Whether the notice is shown.
    /// </summary>
    public bool IsNoticeVisible
    {
        get => this._isNoticeVisible;
        set => this.SetProperty(ref this._isNoticeVisible, value);
    }

    /// <summary>
    /// Whether the notice reports an error.
    /// </summary>
    public bool IsNoticeError
    {
        get => this._isNoticeError;
        set => this.SetProperty(ref this._isNoticeError, value);
    }

    private readonly DispatcherTimer _statusTimer;
    private readonly DispatcherTimer _noticeTimer;
    private PageViewModel? _selectedPage;
    private bool _isQuickConnectOpen;
    private String _quickConnectAddress = String.Empty;
    private bool _isTransfersOpen;
    private String _shareText = String.Empty;
    private String _hashingText = String.Empty;
    private bool _isHashing;
    private String _downloadSpeedText = String.Empty;
    private String _uploadSpeedText = String.Empty;
    private String _modeText = String.Empty;
    private Int32 _readingFileLists;
    private String _noticeText = String.Empty;
    private bool _isNoticeVisible;
    private bool _isNoticeError;
    private bool _isLogOpen;
    private bool _isSingleView;
    private bool _isRearranging;
    private List<String> _mainLayoutOrder;
    private String _windowTitle = DcClient.ApplicationName;
    private bool _hasUnseenErrors;
}
