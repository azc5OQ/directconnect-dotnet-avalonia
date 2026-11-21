using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Search;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that runs a search on all connected hubs and shows the results grouped by TTH.
/// </summary>
public sealed class SearchViewModel : PageViewModel
{
    /// <summary>
    /// Constructor that prepares the type list and the commands.
    /// </summary>
    public SearchViewModel(MainWindowViewModel shell) : base(shell, "New search", "IconSearch", true)
    {
        this._selectedFileType = this.FileTypes[0];
        this.OnSearchCommand = new(this.OnSearchAsync);
        this.OnDownloadCommand = new(this.OnDownload);
        this.OnBrowseFilesCommand = new(this.OnBrowseFiles);
        this.OnCopyMagnetCommand = new(this.OnCopyMagnetAsync);
    }

    /// <summary>
    /// Method that adds a result, merging it into the row with the same TTH.
    /// </summary>
    public void AddResult(SearchResult result)
    {
        String key = result.IsDirectory ? $"dir|{result.Nick}|{result.Path}" : result.Tth;
        SearchResultRowViewModel? row = null;
        bool known = this._rowsByKey.TryGetValue(key, out row);
        if (known && row != null)
        {
            row.AddSource(result);
            return;
        }
        SearchResultRowViewModel created = new(result);
        this._rowsByKey[key] = created;
        this.Results.Add(created);
        this.StatusText = $"{this.Results.Count} files";
        this.MarkUnread(false);
    }

    /// <summary>
    /// Method that queues a result row for download, used by the double click in the view.
    /// </summary>
    public void Download(SearchResultRowViewModel row)
    {
        try
        {
            if (row.IsDirectory)
            {
                this.Shell.ShowNotice("Folders are downloaded from the file list. Use Browse files.", false);
                return;
            }
            foreach (SearchResult source in row.Sources)
            {
                this.Shell.Client.Downloads.QueueSearchResult(source);
            }
            this.Shell.ShowNotice($"Queued {row.FileName}.", false);
        }
        catch (Exception exception)
        {
            AppLog.Error("Queueing a download failed", exception);
            this.Shell.ShowNotice($"Queueing failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that stops routing results to this page after it was closed.
    /// </summary>
    public override void OnClosed()
    {
        if (this.Query != null)
        {
            this.Shell.Client.Search.Stop(this.Query);
        }
    }

    /// <summary>
    /// Method that starts a new search with the typed text, type and minimum size.
    /// </summary>
    private async Task OnSearchAsync()
    {
        String text = this.QueryText.Trim();
        if (text.Length == 0)
        {
            return;
        }
        try
        {
            if (this.Query != null)
            {
                this.Shell.Client.Search.Stop(this.Query);
            }
            this.Results.Clear();
            this._rowsByKey.Clear();
            SearchQuery query = SearchQuery.FromText(text, this.SelectedFileType.Type);
            Double minimumMegabytes = 0;
            bool hasMinimum = Double.TryParse(this.MinSizeText, NumberStyles.Float, CultureInfo.InvariantCulture, out minimumMegabytes);
            if (hasMinimum && minimumMegabytes > 0)
            {
                query.MinSize = (Int64)(minimumMegabytes * 1024 * 1024);
            }
            this.Query = query;
            this.Title = text;
            List<IHub> hubs = this.Shell.Client.Hubs
                .GetHubs()
                .Where(hub => hub.State == HubState.Connected)
                .ToList();
            this.StatusText = hubs.Count switch
            {
                0 => "No hub is connected.",
                1 => "Searching 1 hub",
                _ => $"Searching {hubs.Count} hubs",
            };
            this.HubRepliesText = String.Empty;
            _ = this.CollectHubRepliesAsync(hubs, query);
            await this.Shell.Client.Search.SearchAsync(query);
        }
        catch (Exception exception)
        {
            AppLog.Error("Search failed", exception);
            this.Shell.ShowNotice($"Search failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that shows the chat lines of the hubs that mention searching, for ten seconds after the search was sent. Hubs refuse
    /// a search with such a line, for example a search shorter than four characters or one from a user who shares too little, and
    /// without it the page would show no result and no reason.
    /// </summary>
    private async Task CollectHubRepliesAsync(List<IHub> hubs, SearchQuery query)
    {
        EventHandler<ChatMessage> handler = (sender, message) =>
        {
            IHub? hub = sender as IHub;
            bool mentionsSearch = message.Text.Contains("search", StringComparison.OrdinalIgnoreCase) || message.Text.Contains("поиск", StringComparison.OrdinalIgnoreCase);
            if (hub == null || message.IsSelf || !mentionsSearch)
            {
                return;
            }
            // Only lines of the hub itself, of its bots and operators, and of nicks that are not in the user list, as hub bots
            // often are not; chat of other users that mentions searching is left out.
            HubUser? author = message.Nick.Length == 0 ? null : hub.FindUserByNick(message.Nick);
            bool isFromHub = message.Nick.Length == 0 || author == null || author.IsBot || author.IsOperator;
            if (!isFromHub)
            {
                return;
            }
            String text = message.Text.Length > 300 ? $"{message.Text[..300]}…" : message.Text;
            UiDispatcher.Post(() =>
            {
                if (this.Query != query)
                {
                    return;
                }
                String line = $"{hub.Name}: {text.ReplaceLineEndings(" ")}";
                this.HubRepliesText = this.HubRepliesText.Length == 0 ? line : $"{this.HubRepliesText}{Environment.NewLine}{line}";
            });
        };
        foreach (IHub hub in hubs)
        {
            hub.ChatReceived += handler;
        }
        try
        {
            await Task.Delay(_hubReplyTime);
        }
        finally
        {
            foreach (IHub hub in hubs)
            {
                hub.ChatReceived -= handler;
            }
        }
    }

    /// <summary>
    /// Method that queues the selected row for download.
    /// </summary>
    private void OnDownload()
    {
        SearchResultRowViewModel? row = this.SelectedResult;
        if (row == null)
        {
            return;
        }
        this.Download(row);
    }

    /// <summary>
    /// Method that requests the file list of the first user of the selected row.
    /// </summary>
    private void OnBrowseFiles()
    {
        SearchResultRowViewModel? row = this.SelectedResult;
        if (row == null)
        {
            return;
        }
        SearchResult source = row.Sources[0];
        HubUser? user = this.FindUser(source);
        if (source.Hub == null || user == null)
        {
            this.Shell.ShowNotice($"{source.Nick} is offline.", true);
            return;
        }
        this.Shell.RequestFileList(source.Hub, user);
    }

    /// <summary>
    /// Method that copies a magnet link of the selected row.
    /// </summary>
    private async Task OnCopyMagnetAsync()
    {
        SearchResultRowViewModel? row = this.SelectedResult;
        if (row == null || row.IsDirectory)
        {
            return;
        }
        String link = MagnetLink.Build(row.Tth, row.FileName, row.Size);
        await StorageService.CopyTextAsync(link);
        this.Shell.ShowNotice("Magnet link copied.", false);
    }

    /// <summary>
    /// Method that finds the user who sent a result.
    /// </summary>
    private HubUser? FindUser(SearchResult result)
    {
        if (result.Hub == null)
        {
            return null;
        }
        return result.Cid.Length > 0 ? result.Hub.FindUserByCid(result.Cid) : result.Hub.FindUserByNick(result.Nick);
    }

    /// <summary>
    /// Command to start the search.
    /// </summary>
    public AsyncRelayCommand OnSearchCommand { get; }

    /// <summary>
    /// Command to download the selected row.
    /// </summary>
    public RelayCommand OnDownloadCommand { get; }

    /// <summary>
    /// Command to browse the files of the user of the selected row.
    /// </summary>
    public RelayCommand OnBrowseFilesCommand { get; }

    /// <summary>
    /// Command to copy a magnet link of the selected row.
    /// </summary>
    public AsyncRelayCommand OnCopyMagnetCommand { get; }

    /// <summary>
    /// File types for the type selector.
    /// </summary>
    public IReadOnlyList<SearchFileTypeOption> FileTypes { get; } =
    [
        new SearchFileTypeOption(SearchFileType.Any, "Any"),
        new SearchFileTypeOption(SearchFileType.Audio, "Audio"),
        new SearchFileTypeOption(SearchFileType.Compressed, "Archives"),
        new SearchFileTypeOption(SearchFileType.Document, "Documents"),
        new SearchFileTypeOption(SearchFileType.Executable, "Programs"),
        new SearchFileTypeOption(SearchFileType.Picture, "Pictures"),
        new SearchFileTypeOption(SearchFileType.Video, "Video"),
        new SearchFileTypeOption(SearchFileType.Directory, "Folders"),
        new SearchFileTypeOption(SearchFileType.Tth, "TTH"),
    ];

    /// <summary>
    /// Results grouped by TTH.
    /// </summary>
    public ObservableCollection<SearchResultRowViewModel> Results { get; } = [];

    /// <summary>
    /// Running query, or null before the first search.
    /// </summary>
    public SearchQuery? Query { get; private set; }

    /// <summary>
    /// Text in the search box.
    /// </summary>
    public String QueryText
    {
        get => this._queryText;
        set => this.SetProperty(ref this._queryText, value ?? String.Empty);
    }

    /// <summary>
    /// Minimum size in MiB as typed.
    /// </summary>
    public String MinSizeText
    {
        get => this._minSizeText;
        set => this.SetProperty(ref this._minSizeText, value ?? String.Empty);
    }

    /// <summary>
    /// Selected file type.
    /// </summary>
    public SearchFileTypeOption SelectedFileType
    {
        get => this._selectedFileType;
        set => this.SetProperty(ref this._selectedFileType, value ?? this.FileTypes[0]);
    }

    /// <summary>
    /// Selected result row.
    /// </summary>
    public SearchResultRowViewModel? SelectedResult
    {
        get => this._selectedResult;
        set => this.SetProperty(ref this._selectedResult, value);
    }

    /// <summary>
    /// Search progress and result count.
    /// </summary>
    public String StatusText
    {
        get => this._statusText;
        set => this.SetProperty(ref this._statusText, value);
    }

    /// <summary>
    /// Chat lines about searching that the hubs sent right after the search, one per line with the hub name. Empty when there are none.
    /// </summary>
    public String HubRepliesText
    {
        get => this._hubRepliesText;
        private set
        {
            if (this.SetProperty(ref this._hubRepliesText, value))
            {
                this.OnPropertyChanged(nameof(this.HasHubReplies));
            }
        }
    }

    /// <summary>
    /// Whether HubRepliesText is shown.
    /// </summary>
    public bool HasHubReplies => this._hubRepliesText.Length > 0;

    private static readonly TimeSpan _hubReplyTime = TimeSpan.FromSeconds(10);
    private readonly Dictionary<String, SearchResultRowViewModel> _rowsByKey = new(StringComparer.Ordinal);
    private String _hubRepliesText = String.Empty;
    private String _queryText = String.Empty;
    private String _minSizeText = String.Empty;
    private SearchFileTypeOption _selectedFileType;
    private SearchResultRowViewModel? _selectedResult;
    private String _statusText = "Type a name or a TTH and press Enter.";
}
