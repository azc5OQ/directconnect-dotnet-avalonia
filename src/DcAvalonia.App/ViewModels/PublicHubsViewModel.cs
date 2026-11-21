using System.Collections.ObjectModel;
using Avalonia.Collections;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.HubList;
using DcAvalonia.Core.Settings;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows the public hub lists: load a list, filter it, connect to a hub or add it to the favorites.
/// </summary>
public sealed class PublicHubsViewModel : PageViewModel
{
    /// <summary>
    /// Source entry that loads and merges every hub list.
    /// </summary>
    public const String AllListsSource = "All lists";

    /// <summary>
    /// Constructor that prepares the filtered view of the hub rows.
    /// </summary>
    public PublicHubsViewModel(MainWindowViewModel shell) : base(shell, "Explore hubs", "IconGlobe", false)
    {
        this.HubsView = new DataGridCollectionView(this._hubs)
        {
            Filter = this.FilterHub,
        };
        this.HubsView.SortDescriptions.Add(DataGridSortDescription.FromPath(nameof(PublicHubRow.Users), System.ComponentModel.ListSortDirection.Descending));
        this.Sources = new ObservableCollection<String>([AllListsSource, .. shell.Client.Settings.HubListUrls]);
        this._selectedSource = AllListsSource;
        this.OnRefreshCommand = new(this.OnRefreshAsync);
        this.OnConnectCommand = new(this.OnConnect);
        this.OnAddFavoriteCommand = new(this.OnAddFavorite);
        this.OnViewInfoCommand = new(this.OnViewInfo);
        this.OnCopyAddressCommand = new(this.OnCopyAddressAsync);
    }

    /// <summary>
    /// Method that loads the selected list when nothing was loaded yet.
    /// </summary>
    public async Task LoadIfEmptyAsync()
    {
        if (this._hubs.Count > 0 || this.IsLoading)
        {
            return;
        }
        await this.OnRefreshAsync();
    }

    /// <summary>
    /// Method that connects to a hub row, used by the double click in the view.
    /// </summary>
    public void Connect(PublicHubRow row)
    {
        this.Shell.OpenHub(row.Address);
    }

    /// <summary>
    /// Method that downloads and shows the selected hub list.
    /// </summary>
    private async Task OnRefreshAsync()
    {
        String url = this.SelectedSource;
        if (url.Length == 0)
        {
            return;
        }
        try
        {
            this.IsLoading = true;
            if (url == AllListsSource)
            {
                await this.LoadAllListsAsync();
                return;
            }
            this.StatusText = $"Loading {url}";
            IReadOnlyList<PublicHubEntry> entries = await this.Shell.Client.PublicHubs.LoadAsync(url, CancellationToken.None);
            this._hubs.Clear();
            foreach (PublicHubEntry entry in entries)
            {
                this._hubs.Add(new PublicHubRow(entry));
            }
            String origin = this.Shell.Client.PublicHubs.LastLoadedFromCache ? "cached copy" : "downloaded";
            this.StatusText = $"{entries.Count} hubs, {origin} {DateTime.Now:HH:mm}";
        }
        catch (Exception exception)
        {
            AppLog.Error($"Loading hub list {url} failed", exception);
            this.StatusText = $"Loading failed: {exception.Message}";
        }
        finally
        {
            this.IsLoading = false;
        }
    }

    /// <summary>
    /// Method that loads all hub lists at the same time and merges them. A hub on several lists appears once,
    /// with the entry that reports the most users.
    /// </summary>
    private async Task LoadAllListsAsync()
    {
        List<String> urls = [.. this.Shell.Client.Settings.HubListUrls];
        this.StatusText = $"Loading {urls.Count} hub lists";
        Task<IReadOnlyList<PublicHubEntry>?>[] loads = urls
            .Select(this.TryLoadAsync)
            .ToArray();
        IReadOnlyList<PublicHubEntry>?[] results = await Task.WhenAll(loads);
        Dictionary<String, PublicHubEntry> merged = new(StringComparer.OrdinalIgnoreCase);
        Int32 loadedLists = 0;
        foreach (IReadOnlyList<PublicHubEntry>? entries in results)
        {
            if (entries == null)
            {
                continue;
            }
            loadedLists++;
            foreach (PublicHubEntry entry in entries)
            {
                String key = NormalizeAddress(entry.Address);
                PublicHubEntry? existing = null;
                bool known = merged.TryGetValue(key, out existing);
                if (known && existing != null && existing.Users >= entry.Users)
                {
                    continue;
                }
                merged[key] = entry;
            }
        }
        this._hubs.Clear();
        foreach (PublicHubEntry entry in merged.Values)
        {
            this._hubs.Add(new PublicHubRow(entry));
        }
        this.StatusText = $"{merged.Count} hubs from {loadedLists} of {urls.Count} lists, {DateTime.Now:HH:mm}";
    }

    /// <summary>
    /// Method that loads one list for the merged view and returns null when it fails, so one broken list does not stop the others.
    /// </summary>
    private async Task<IReadOnlyList<PublicHubEntry>?> TryLoadAsync(String url)
    {
        try
        {
            return await this.Shell.Client.PublicHubs.LoadAsync(url, CancellationToken.None);
        }
        catch (Exception exception)
        {
            AppLog.Warn($"Hub list {url} skipped: {exception.Message}");
            return null;
        }
    }

    /// <summary>
    /// Method that turns an address into a key for finding the same hub on several lists.
    /// </summary>
    private static String NormalizeAddress(String address)
    {
        String trimmed = address.Trim().TrimEnd('/').ToLowerInvariant();
        bool hasScheme = trimmed.Contains("://", StringComparison.Ordinal);
        String withScheme = hasScheme ? trimmed : $"dchub://{trimmed}";
        bool isDefaultPort = withScheme.StartsWith("dchub://", StringComparison.Ordinal) && !withScheme.Substring(8).Contains(':');
        return isDefaultPort ? $"{withScheme}:411" : withScheme;
    }

    /// <summary>
    /// Method that connects to the selected hub.
    /// </summary>
    private void OnConnect()
    {
        PublicHubRow? row = this.SelectedHub;
        if (row == null)
        {
            return;
        }
        this.Connect(row);
    }

    /// <summary>
    /// Method that shows everything the hub lists say about the selected hub.
    /// </summary>
    private void OnViewInfo()
    {
        PublicHubRow? row = this.SelectedHub;
        if (row == null)
        {
            return;
        }
        this.Shell.InfoDialog.Open(row.Name,
        [
            ("Address", row.Address),
            ("Protocol", row.Protocol),
            ("Description", row.Description),
            ("Users", row.Users.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("Share", row.SharedText),
            ("Minimum share", row.MinShareText),
            ("Country", row.Country),
        ]);
    }

    /// <summary>
    /// Method that copies the address of the selected hub to the clipboard.
    /// </summary>
    private async Task OnCopyAddressAsync()
    {
        PublicHubRow? row = this.SelectedHub;
        if (row == null)
        {
            return;
        }
        await StorageService.CopyTextAsync(row.Address);
    }

    /// <summary>
    /// Method that adds the selected hub to the favorites.
    /// </summary>
    private void OnAddFavorite()
    {
        try
        {
            PublicHubRow? row = this.SelectedHub;
            if (row == null)
            {
                return;
            }
            FavoriteHub favorite = new()
            {
                Name = row.Name,
                Address = row.Address,
                Description = row.Description,
            };
            this.Shell.Client.Favorites.AddOrUpdate(favorite);
            this.Shell.ShowNotice($"{row.Name} was added to the favorites.", false);
        }
        catch (Exception exception)
        {
            AppLog.Error("Adding a favorite failed", exception);
            this.Shell.ShowNotice($"Adding the favorite failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that checks whether a row matches the filter text.
    /// </summary>
    private bool FilterHub(Object item)
    {
        if (item is not PublicHubRow row)
        {
            return false;
        }
        String filter = this._filterText.Trim().ToLowerInvariant();
        if (filter.Length == 0)
        {
            return true;
        }
        return filter
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(word => row.SearchText.Contains(word, StringComparison.Ordinal));
    }

    /// <summary>
    /// Command to download the selected hub list again.
    /// </summary>
    public AsyncRelayCommand OnRefreshCommand { get; }

    /// <summary>
    /// Command to connect to the selected hub.
    /// </summary>
    public RelayCommand OnConnectCommand { get; }

    /// <summary>
    /// Command to add the selected hub to the favorites.
    /// </summary>
    public RelayCommand OnAddFavoriteCommand { get; }

    /// <summary>
    /// Command to show the details of the selected hub.
    /// </summary>
    public RelayCommand OnViewInfoCommand { get; }

    /// <summary>
    /// Command to copy the address of the selected hub.
    /// </summary>
    public AsyncRelayCommand OnCopyAddressCommand { get; }

    /// <summary>
    /// Filtered and sorted hub rows for the table.
    /// </summary>
    public DataGridCollectionView HubsView { get; }

    /// <summary>
    /// Hub list addresses.
    /// </summary>
    public ObservableCollection<String> Sources { get; }

    /// <summary>
    /// Selected hub list address.
    /// </summary>
    public String SelectedSource
    {
        get => this._selectedSource;
        set
        {
            bool changed = this.SetProperty(ref this._selectedSource, value ?? String.Empty);
            if (changed)
            {
                _ = this.OnRefreshAsync();
            }
        }
    }

    /// <summary>
    /// Text in the filter box.
    /// </summary>
    public String FilterText
    {
        get => this._filterText;
        set
        {
            bool changed = this.SetProperty(ref this._filterText, value ?? String.Empty);
            if (changed)
            {
                this.HubsView.Refresh();
            }
        }
    }

    /// <summary>
    /// Selected hub row.
    /// </summary>
    public PublicHubRow? SelectedHub
    {
        get => this._selectedHub;
        set => this.SetProperty(ref this._selectedHub, value);
    }

    /// <summary>
    /// Whether a list is loading.
    /// </summary>
    public bool IsLoading
    {
        get => this._isLoading;
        set => this.SetProperty(ref this._isLoading, value);
    }

    /// <summary>
    /// Result of the last load.
    /// </summary>
    public String StatusText
    {
        get => this._statusText;
        set => this.SetProperty(ref this._statusText, value);
    }

    private readonly ObservableCollection<PublicHubRow> _hubs = [];
    private String _selectedSource;
    private String _filterText = String.Empty;
    private PublicHubRow? _selectedHub;
    private bool _isLoading;
    private String _statusText = String.Empty;
}
