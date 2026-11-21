using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Share;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that holds one tab of a file list explorer: the open folder, its back and forward history, the filter, the view mode and the selection.
/// </summary>
public sealed class FileBrowserTabViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that opens the given folder in the given view mode.
    /// </summary>
    public FileBrowserTabViewModel(FileListViewModel owner, FileListDirectory directory, FileViewMode viewMode)
    {
        this._owner = owner;
        this._directory = directory;
        this._viewMode = viewMode;
        this._iconSize = owner.DefaultIconSize;
        this.OnBackCommand = new(this.OnBack);
        this.OnForwardCommand = new(this.OnForward);
        this.OnUpCommand = new(this.OnUp);
        this.OnOpenCommand = new(this.OnOpen);
        this.OnOpenInNewTabCommand = new(this.OnOpenInNewTab);
        this.OnDownloadCommand = new(this.OnDownload);
        this.OnDownloadToCommand = new(this.OnDownloadToAsync);
        this.OnDownloadFolderCommand = new(this.OnDownloadFolder);
        this.OnSearchSourcesCommand = new(this.OnSearchSources);
        this.OnCopyMagnetCommand = new(this.OnCopyMagnetAsync);
        this.OnCopyNameCommand = new(this.OnCopyNameAsync);
        this.OnCopyPathCommand = new(this.OnCopyPathAsync);
        this.OnPropertiesCommand = new(this.OnProperties);
        this.OnClosePropertiesCommand = new(this.OnCloseProperties);
        this.OnSetViewModeCommand = new(this.OnSetViewMode);
        this.OnNavigateCrumbCommand = new(this.OnNavigateCrumb);
        this.OnCloseCommand = new(this.OnClose);
        this.LoadDirectory();
    }

    /// <summary>
    /// Method that opens a folder and records the current one in the back history.
    /// </summary>
    public void Navigate(FileListDirectory directory)
    {
        if (directory == this._directory)
        {
            return;
        }
        this._back.Push(this._directory);
        this._forward.Clear();
        this._directory = directory;
        this.LoadDirectory();
    }

    /// <summary>
    /// Method that opens a folder entry, or queues a file entry for download.
    /// </summary>
    public void OpenEntry(FileListEntryViewModel entry)
    {
        if (entry.Directory != null)
        {
            this.Navigate(entry.Directory);
            return;
        }
        this._owner.QueueEntries([entry], null);
    }

    /// <summary>
    /// Method that returns the tab title, which screen readers announce for the tab.
    /// </summary>
    public override String ToString()
    {
        return this.Title;
    }

    /// <summary>
    /// Method that stores the entries selected in the view. Entries that are not in the open folder are dropped,
    /// since a list control can report its old selection while it switches to the content of another folder.
    /// </summary>
    public void SetSelection(IEnumerable<FileListEntryViewModel> entries)
    {
        HashSet<FileListEntryViewModel> current = [.. this._entries];
        this._selection = entries
            .Where(current.Contains)
            .ToList();
        this.RaiseSelectionChanged();
    }

    /// <summary>
    /// Method that raises the change of every property that depends on the selection.
    /// </summary>
    private void RaiseSelectionChanged()
    {
        this.OnPropertyChanged(nameof(this.SelectedEntries));
        this.OnPropertyChanged(nameof(this.SelectedEntry));
        this.OnPropertyChanged(nameof(this.HasFolderSelected));
        this.OnPropertyChanged(nameof(this.HasFileSelected));
        this.OnPropertyChanged(nameof(this.StatusText));
    }

    /// <summary>
    /// Method that fills the content, the path and the history state from the open folder.
    /// The filter is cleared, since it belonged to the previous folder.
    /// </summary>
    private void LoadDirectory()
    {
        this._filterText = String.Empty;
        this.OnPropertyChanged(nameof(this.FilterText));
        this.RebuildEntries();
        this.RebuildBreadcrumbs();
        this.OnPropertyChanged(nameof(this.Directory));
        this.OnPropertyChanged(nameof(this.Title));
        this.OnPropertyChanged(nameof(this.CanGoBack));
        this.OnPropertyChanged(nameof(this.CanGoForward));
        this.OnPropertyChanged(nameof(this.CanGoUp));
        this._owner.OnTabNavigated(this);
    }

    /// <summary>
    /// Method that lists the subfolders and then the files of the open folder that match the filter.
    /// </summary>
    private void RebuildEntries()
    {
        _ = this.RebuildEntriesAsync();
    }

    /// <summary>
    /// Method that prepares the entries of the open folder on a worker thread, so the window stays usable while a folder
    /// with many thousand entries is sorted. The loading sign shows when this takes longer than a moment.
    /// </summary>
    private async Task RebuildEntriesAsync()
    {
        Int32 request = ++this._rebuildRequest;
        FileListDirectory directory = this._directory;
        String filter = this._filterText.Trim();
        try
        {
            Task<List<FileListEntryViewModel>> work = Task.Run(() => BuildEntries(directory, filter));
            Task finished = await Task.WhenAny(work, Task.Delay(150));
            if (finished != work && request == this._rebuildRequest)
            {
                this.IsLoading = true;
            }
            List<FileListEntryViewModel> entries = await work;

            // Another folder or filter was chosen meanwhile. Its own run sets the entries.
            if (request != this._rebuildRequest)
            {
                return;
            }
            this.Entries = entries;
            this._selection = [];
            this.RaiseSelectionChanged();
        }
        finally
        {
            if (request == this._rebuildRequest)
            {
                this.IsLoading = false;
            }
        }
    }

    /// <summary>
    /// Method that lists the subfolders and then the files of a folder that match the filter, each group sorted by name.
    /// </summary>
    private static List<FileListEntryViewModel> BuildEntries(FileListDirectory directory, String filter)
    {
        IEnumerable<FileListEntryViewModel> folders = directory.Directories
            .Where(child => filter.Length == 0 || child.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(child => child.Name, StringComparer.OrdinalIgnoreCase)
            .Select(child => new FileListEntryViewModel(child));
        IEnumerable<FileListEntryViewModel> files = directory.Files
            .Where(file => filter.Length == 0 || file.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase)
            .Select(file => new FileListEntryViewModel(file));
        return folders
            .Concat(files)
            .ToList();
    }

    /// <summary>
    /// Whether the entries of the open folder are being prepared. The view shows a loading sign meanwhile.
    /// </summary>
    public bool IsLoading
    {
        get => this._isLoading;
        private set => this.SetProperty(ref this._isLoading, value);
    }

    /// <summary>
    /// Method that builds the clickable path from the root to the open folder.
    /// </summary>
    private void RebuildBreadcrumbs()
    {
        List<FileListDirectory> chain = [];
        for (FileListDirectory? current = this._directory; current != null; current = current.Parent)
        {
            chain.Insert(0, current);
        }
        this.Breadcrumbs = chain
            .Select((directory, index) => new BreadcrumbItem(directory, index == 0 ? this._owner.Nick : directory.Name, index == 0))
            .ToList();
    }

    /// <summary>
    /// Method that goes back to the previous folder.
    /// </summary>
    private void OnBack()
    {
        if (this._back.Count == 0)
        {
            return;
        }
        this._forward.Push(this._directory);
        this._directory = this._back.Pop();
        this.LoadDirectory();
    }

    /// <summary>
    /// Method that goes forward to the folder left with Back.
    /// </summary>
    private void OnForward()
    {
        if (this._forward.Count == 0)
        {
            return;
        }
        this._back.Push(this._directory);
        this._directory = this._forward.Pop();
        this.LoadDirectory();
    }

    /// <summary>
    /// Method that opens the parent folder.
    /// </summary>
    private void OnUp()
    {
        FileListDirectory? parent = this._directory.Parent;
        if (parent == null)
        {
            return;
        }
        this.Navigate(parent);
    }

    /// <summary>
    /// Method that opens the selected folder, or downloads the selected files.
    /// </summary>
    private void OnOpen()
    {
        FileListEntryViewModel? folder = this._selection.FirstOrDefault(entry => entry.IsFolder);
        if (folder != null && this._selection.Count == 1)
        {
            this.OpenEntry(folder);
            return;
        }
        this.OnDownload();
    }

    /// <summary>
    /// Method that opens each selected folder in its own new tab.
    /// </summary>
    private void OnOpenInNewTab()
    {
        List<FileListDirectory> folders = this._selection
            .Where(entry => entry.Directory != null)
            .Select(entry => entry.Directory!)
            .ToList();
        if (folders.Count == 0)
        {
            this._owner.OpenTab(this._directory, true);
            return;
        }
        for (Int32 index = 0; index < folders.Count; index++)
        {
            this._owner.OpenTab(folders[index], index == 0);
        }
    }

    /// <summary>
    /// Method that queues the selected files and folders into the download folder.
    /// </summary>
    private void OnDownload()
    {
        if (this._selection.Count == 0)
        {
            this._owner.ShowNotice("Select files or folders first.", true);
            return;
        }
        this._owner.QueueEntries(this._selection, null);
    }

    /// <summary>
    /// Method that asks for a folder and queues the selected files and folders into it.
    /// </summary>
    private async Task OnDownloadToAsync()
    {
        if (this._selection.Count == 0)
        {
            this._owner.ShowNotice("Select files or folders first.", true);
            return;
        }
        List<FileListEntryViewModel> entries = this._selection.ToList();
        String? folder = await StorageService.PickFolderAsync("Download to");
        if (folder == null)
        {
            return;
        }
        if (folder.Length == 0)
        {
            this._owner.ShowNotice(StorageService.NoLocalPathMessage, true);
            return;
        }
        bool writable = await PlatformStorage.CanWriteAsync(folder);
        if (!writable)
        {
            this._owner.ShowNotice(PlatformStorage.GetWriteError(folder), true);
            return;
        }
        this._owner.QueueEntries(entries, folder);
    }

    /// <summary>
    /// Method that queues everything in the open folder.
    /// </summary>
    private void OnDownloadFolder()
    {
        if (this._directory.Parent == null)
        {
            List<FileListEntryViewModel> shared = this._directory.Directories
                .Select(child => new FileListEntryViewModel(child))
                .ToList();
            this._owner.QueueEntries(shared, null);
            return;
        }
        this._owner.QueueEntries([new FileListEntryViewModel(this._directory)], null);
    }

    /// <summary>
    /// Method that starts a TTH search for the selected file to find more users who have it.
    /// </summary>
    private void OnSearchSources()
    {
        FileListEntryViewModel? file = this._selection.FirstOrDefault(entry => entry.HasTth);
        if (file == null)
        {
            this._owner.ShowNotice("Select a file first.", true);
            return;
        }
        this._owner.SearchTth(file.Tth);
    }

    /// <summary>
    /// Method that copies magnet links of the selected files, one per line.
    /// </summary>
    private async Task OnCopyMagnetAsync()
    {
        List<String> links = this._selection
            .Where(entry => entry.HasTth)
            .Select(entry => MagnetLink.Build(entry.Tth, entry.Name, entry.Size))
            .ToList();
        if (links.Count == 0)
        {
            this._owner.ShowNotice("Folders have no magnet link. Select files.", true);
            return;
        }
        await StorageService.CopyTextAsync(String.Join(Environment.NewLine, links));
        this._owner.ShowNotice(links.Count == 1 ? "Magnet link copied." : $"{links.Count} magnet links copied.", false);
    }

    /// <summary>
    /// Method that copies the names of the selected entries, one per line.
    /// </summary>
    private async Task OnCopyNameAsync()
    {
        if (this._selection.Count == 0)
        {
            return;
        }
        IEnumerable<String> names = this._selection.Select(entry => entry.Name);
        await StorageService.CopyTextAsync(String.Join(Environment.NewLine, names));
        this._owner.ShowNotice("Copied.", false);
    }

    /// <summary>
    /// Method that copies the paths of the selected entries inside the file list, one per line.
    /// </summary>
    private async Task OnCopyPathAsync()
    {
        if (this._selection.Count == 0)
        {
            return;
        }
        IEnumerable<String> paths = this._selection.Select(entry => entry.VirtualPath);
        await StorageService.CopyTextAsync(String.Join(Environment.NewLine, paths));
        this._owner.ShowNotice("Copied.", false);
    }

    /// <summary>
    /// Method that shows the properties of the selected entry.
    /// </summary>
    private void OnProperties()
    {
        FileListEntryViewModel? entry = this.SelectedEntry;
        if (entry == null)
        {
            return;
        }
        this.PropertiesEntry = entry;
    }

    /// <summary>
    /// Method that hides the properties panel.
    /// </summary>
    private void OnCloseProperties()
    {
        this.PropertiesEntry = null;
    }

    /// <summary>
    /// Method that switches the view mode given by name.
    /// </summary>
    private void OnSetViewMode(String? name)
    {
        FileViewMode mode = FileViewMode.Details;
        bool parsed = Enum.TryParse(name, out mode);
        if (!parsed)
        {
            return;
        }
        this.ViewMode = mode;
    }

    /// <summary>
    /// Method that opens a folder from the clickable path.
    /// </summary>
    private void OnNavigateCrumb(BreadcrumbItem? item)
    {
        if (item == null)
        {
            return;
        }
        this.Navigate(item.Directory);
    }

    /// <summary>
    /// Method that closes this tab.
    /// </summary>
    private void OnClose()
    {
        this._owner.CloseTab(this);
    }

    /// <summary>
    /// Command to go back to the previous folder.
    /// </summary>
    public RelayCommand OnBackCommand { get; }

    /// <summary>
    /// Command to go forward in the folder history.
    /// </summary>
    public RelayCommand OnForwardCommand { get; }

    /// <summary>
    /// Command to open the parent folder.
    /// </summary>
    public RelayCommand OnUpCommand { get; }

    /// <summary>
    /// Command to open the selected folder or download the selected files.
    /// </summary>
    public RelayCommand OnOpenCommand { get; }

    /// <summary>
    /// Command to open the selected folders in new tabs.
    /// </summary>
    public RelayCommand OnOpenInNewTabCommand { get; }

    /// <summary>
    /// Command to download the selected entries.
    /// </summary>
    public RelayCommand OnDownloadCommand { get; }

    /// <summary>
    /// Command to download the selected entries into a chosen folder.
    /// </summary>
    public AsyncRelayCommand OnDownloadToCommand { get; }

    /// <summary>
    /// Command to download everything in the open folder.
    /// </summary>
    public RelayCommand OnDownloadFolderCommand { get; }

    /// <summary>
    /// Command to search other users for the selected file.
    /// </summary>
    public RelayCommand OnSearchSourcesCommand { get; }

    /// <summary>
    /// Command to copy magnet links of the selected files.
    /// </summary>
    public AsyncRelayCommand OnCopyMagnetCommand { get; }

    /// <summary>
    /// Command to copy the names of the selected entries.
    /// </summary>
    public AsyncRelayCommand OnCopyNameCommand { get; }

    /// <summary>
    /// Command to copy the paths of the selected entries.
    /// </summary>
    public AsyncRelayCommand OnCopyPathCommand { get; }

    /// <summary>
    /// Command to show the properties of the selected entry.
    /// </summary>
    public RelayCommand OnPropertiesCommand { get; }

    /// <summary>
    /// Command to hide the properties panel.
    /// </summary>
    public RelayCommand OnClosePropertiesCommand { get; }

    /// <summary>
    /// Command to switch the view mode given by name.
    /// </summary>
    public RelayCommand<String> OnSetViewModeCommand { get; }

    /// <summary>
    /// Command to open a folder from the clickable path.
    /// </summary>
    public RelayCommand<BreadcrumbItem> OnNavigateCrumbCommand { get; }

    /// <summary>
    /// Command to close this tab.
    /// </summary>
    public RelayCommand OnCloseCommand { get; }

    /// <summary>
    /// The open folder.
    /// </summary>
    public FileListDirectory Directory => this._directory;

    /// <summary>
    /// Tab title: the folder name, or the user's nick for the root.
    /// </summary>
    public String Title => this._directory.Parent == null ? this._owner.Nick : this._directory.Name;

    /// <summary>
    /// Subfolders and files of the open folder that match the filter.
    /// </summary>
    public IReadOnlyList<FileListEntryViewModel> Entries
    {
        get => this._entries;
        private set
        {
            bool changed = this.SetProperty(ref this._entries, value);
            if (!changed)
            {
                return;
            }
            this.OnPropertyChanged(nameof(this.IsEmpty));
            this.OnPropertyChanged(nameof(this.EmptyText));
        }
    }

    /// <summary>
    /// Whether nothing is shown in the content area.
    /// </summary>
    public bool IsEmpty => this._entries.Count == 0;

    /// <summary>
    /// Text shown in place of an empty content area. Before the file list arrived it tells that, instead of an empty folder.
    /// </summary>
    public String EmptyText
    {
        get
        {
            if (!this._owner.IsListLoaded)
            {
                return this._owner.SummaryText;
            }
            return this._filterText.Trim().Length > 0 ? "No names in this folder match the filter." : "This folder is empty.";
        }
    }

    /// <summary>
    /// Method that shows EmptyText again, when the state of the file list request changed.
    /// </summary>
    public void RefreshEmptyText()
    {
        this.OnPropertyChanged(nameof(this.EmptyText));
    }

    /// <summary>
    /// Folders from the root to the open folder.
    /// </summary>
    public IReadOnlyList<BreadcrumbItem> Breadcrumbs
    {
        get => this._breadcrumbs;
        private set => this.SetProperty(ref this._breadcrumbs, value);
    }

    /// <summary>
    /// Text that limits the content to matching names.
    /// </summary>
    public String FilterText
    {
        get => this._filterText;
        set
        {
            bool changed = this.SetProperty(ref this._filterText, value ?? String.Empty);
            if (!changed)
            {
                return;
            }
            this.RebuildEntries();
            this.OnPropertyChanged(nameof(this.StatusText));
        }
    }

    /// <summary>
    /// How the content is shown.
    /// </summary>
    public FileViewMode ViewMode
    {
        get => this._viewMode;
        set
        {
            bool changed = this.SetProperty(ref this._viewMode, value);
            if (!changed)
            {
                return;
            }
            this.OnPropertyChanged(nameof(this.IsDetails));
            this.OnPropertyChanged(nameof(this.IsList));
            this.OnPropertyChanged(nameof(this.IsSmallIcons));
            this.OnPropertyChanged(nameof(this.IsLargeIcons));
            this.OnPropertyChanged(nameof(this.IsTiles));
            this.OnPropertyChanged(nameof(this.IsItemsView));
            this._owner.RememberViewMode(value);
        }
    }

    /// <summary>
    /// Size of the icons in percent of the normal size, from MinIconSize to MaxIconSize in steps of 10. The slider in the bar and
    /// Ctrl with the mouse wheel over the content change it, and the view turns it into the pixel sizes of each view mode.
    /// </summary>
    public Double IconSize
    {
        get => this._iconSize;
        set
        {
            Double rounded = Math.Clamp(Math.Round(value / 10) * 10, MinIconSize, MaxIconSize);
            bool changed = this.SetProperty(ref this._iconSize, rounded);
            if (!changed)
            {
                return;
            }
            this.OnPropertyChanged(nameof(this.IconSizeText));
            this._owner.RememberIconSize((Int32)rounded);
        }
    }

    /// <summary>
    /// Icon size as shown next to the slider, for example "100 %".
    /// </summary>
    public String IconSizeText => $"{this._iconSize:0} %";

    /// <summary>
    /// Whether the details table is shown.
    /// </summary>
    public bool IsDetails => this._viewMode == FileViewMode.Details;

    /// <summary>
    /// Whether the list view is shown.
    /// </summary>
    public bool IsList => this._viewMode == FileViewMode.List;

    /// <summary>
    /// Whether small icons are shown.
    /// </summary>
    public bool IsSmallIcons => this._viewMode == FileViewMode.SmallIcons;

    /// <summary>
    /// Whether large icons are shown.
    /// </summary>
    public bool IsLargeIcons => this._viewMode == FileViewMode.LargeIcons;

    /// <summary>
    /// Whether tiles are shown.
    /// </summary>
    public bool IsTiles => this._viewMode == FileViewMode.Tiles;

    /// <summary>
    /// Whether one of the icon views is shown instead of the details table.
    /// </summary>
    public bool IsItemsView => this._viewMode != FileViewMode.Details;

    /// <summary>
    /// Whether Back has a folder to go to.
    /// </summary>
    public bool CanGoBack => this._back.Count > 0;

    /// <summary>
    /// Whether Forward has a folder to go to.
    /// </summary>
    public bool CanGoForward => this._forward.Count > 0;

    /// <summary>
    /// Whether the open folder has a parent.
    /// </summary>
    public bool CanGoUp => this._directory.Parent != null;

    /// <summary>
    /// Entries selected in the view.
    /// </summary>
    public IReadOnlyList<FileListEntryViewModel> SelectedEntries => this._selection;

    /// <summary>
    /// First selected entry, or null.
    /// </summary>
    public FileListEntryViewModel? SelectedEntry => this._selection.FirstOrDefault();

    /// <summary>
    /// Whether the selection contains a folder.
    /// </summary>
    public bool HasFolderSelected => this._selection.Any(entry => entry.IsFolder);

    /// <summary>
    /// Whether the selection contains a file.
    /// </summary>
    public bool HasFileSelected => this._selection.Any(entry => !entry.IsFolder);

    /// <summary>
    /// Number of entries and of selected entries with their size.
    /// </summary>
    public String StatusText
    {
        get
        {
            String items = this._entries.Count == 1 ? "1 item" : $"{this._entries.Count} items";
            if (this._selection.Count == 0)
            {
                return items;
            }
            Int64 size = this._selection.Sum(entry => entry.Size);
            return $"{items}, {this._selection.Count} selected ({ByteSize.Format(size)})";
        }
    }

    /// <summary>
    /// Entry whose properties are shown, or null when the panel is hidden.
    /// </summary>
    public FileListEntryViewModel? PropertiesEntry
    {
        get => this._propertiesEntry;
        private set
        {
            bool changed = this.SetProperty(ref this._propertiesEntry, value);
            if (changed)
            {
                this.OnPropertyChanged(nameof(this.IsPropertiesOpen));
            }
        }
    }

    /// <summary>
    /// Whether the properties panel is shown.
    /// </summary>
    public bool IsPropertiesOpen => this._propertiesEntry != null;

    /// <summary>
    /// Whether this tab is the one shown.
    /// </summary>
    public bool IsActive
    {
        get => this._isActive;
        set => this.SetProperty(ref this._isActive, value);
    }

    /// <summary>
    /// Smallest icon size in percent of the normal size.
    /// </summary>
    public const Int32 MinIconSize = 50;

    /// <summary>
    /// Largest icon size in percent of the normal size.
    /// </summary>
    public const Int32 MaxIconSize = 250;

    private readonly FileListViewModel _owner;
    private readonly Stack<FileListDirectory> _back = new();
    private readonly Stack<FileListDirectory> _forward = new();
    private FileListDirectory _directory;
    private IReadOnlyList<FileListEntryViewModel> _entries = [];
    private IReadOnlyList<BreadcrumbItem> _breadcrumbs = [];
    private List<FileListEntryViewModel> _selection = [];
    private String _filterText = String.Empty;
    private Int32 _rebuildRequest;
    private bool _isLoading;
    private FileViewMode _viewMode;
    private Double _iconSize;
    private FileListEntryViewModel? _propertiesEntry;
    private bool _isActive;
}
