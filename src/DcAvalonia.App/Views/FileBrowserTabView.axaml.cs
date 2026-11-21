using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DcAvalonia.App.ViewModels;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows one tab of a file list explorer. It passes the selection of the table or the icon list to the view model
/// and switches the icon list between the list, small icon, large icon and tile layouts.
/// </summary>
public partial class FileBrowserTabView : UserControl
{
    /// <summary>
    /// Constructor that loads the XAML and attaches selection, double click and Enter handling.
    /// </summary>
    public FileBrowserTabView()
    {
        this.InitializeComponent();
        DataGridHelper.Attach(this.DetailsGrid, this.OnOpenItem);
        this.DetailsGrid.SelectionChanged += this.OnGridSelectionChanged;
        this.ItemsList.SelectionChanged += this.OnListSelectionChanged;
        this.ItemsList.DoubleTapped += this.OnListDoubleTapped;
        this.ContentPanel.AddHandler(InputElement.KeyDownEvent, this.OnContentKeyDown, RoutingStrategies.Tunnel);
        // Tunnel routing, because the scroll viewers of the list and the table handle the wheel before it would bubble up.
        this.ContentPanel.AddHandler(InputElement.PointerWheelChangedEvent, this.OnContentWheel, RoutingStrategies.Tunnel);
    }

    /// <summary>
    /// Method that follows the view mode of the new view model.
    /// </summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (this._tab != null)
        {
            this._tab.PropertyChanged -= this.OnTabPropertyChanged;
        }
        this._tab = this.DataContext as FileBrowserTabViewModel;
        if (this._tab == null)
        {
            return;
        }
        this._tab.PropertyChanged += this.OnTabPropertyChanged;
        this.ApplyViewMode();
        this.ApplyIconSize();
    }

    /// <summary>
    /// Method that applies a new icon size, or a new view mode and keeps the selection when the other control takes over.
    /// </summary>
    private void OnTabPropertyChanged(Object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(FileBrowserTabViewModel.IconSize))
        {
            this.ApplyIconSize();
            return;
        }
        if (args.PropertyName != nameof(FileBrowserTabViewModel.ViewMode))
        {
            return;
        }
        this.ApplyViewMode();
        Dispatcher.UIThread.Post(this.RestoreSelection, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Method that turns the icon size of the tab, in percent, into the pixel sizes the item templates and the table read as
    /// resources of the content panel. The icons and the boxes behind them grow with the size; the widths of the items grow by the
    /// same number of pixels, so names keep their room. The text keeps its size.
    /// </summary>
    private void ApplyIconSize()
    {
        Double scale = (this._tab?.IconSize ?? 100) / 100;
        IResourceDictionary resources = this.ContentPanel.Resources;
        Double smallSize = Math.Round(16 * scale);
        resources["FileIconSmallSize"] = smallSize;
        resources["FileIconSmallItemWidth"] = 204 + smallSize;
        Double largeBox = Math.Round(64 * scale);
        resources["FileIconLargeBoxSize"] = largeBox;
        resources["FileIconLargeSymbolSize"] = Math.Round(34 * scale);
        resources["FileIconLargeCornerRadius"] = new CornerRadius(Math.Round(14 * scale));
        resources["FileIconLargeItemWidth"] = Math.Max(84, largeBox + 44);
        Double tileBox = Math.Round(44 * scale);
        resources["FileIconTileBoxSize"] = tileBox;
        resources["FileIconTileSymbolSize"] = Math.Round(24 * scale);
        resources["FileIconTileCornerRadius"] = new CornerRadius(Math.Round(10 * scale));
        resources["FileIconTileItemWidth"] = 226 + tileBox;
        // The table keeps its row layout, so its icons stop growing at 30 pixels, the size at 200 %.
        resources["FileIconDetailsSize"] = Math.Min(Math.Round(15 * scale), 30);
    }

    /// <summary>
    /// Method that changes the icon size by 10 percent for each step of the mouse wheel while Ctrl is held, as desktop file managers do.
    /// </summary>
    private void OnContentWheel(Object? sender, PointerWheelEventArgs args)
    {
        bool isControlHeld = args.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (!isControlHeld || this._tab == null || args.Delta.Y == 0)
        {
            return;
        }
        this._tab.IconSize += args.Delta.Y > 0 ? 10 : -10;
        args.Handled = true;
    }

    /// <summary>
    /// Method that sets the layout, the item template and the scroll direction of the icon list for the current view mode.
    /// </summary>
    private void ApplyViewMode()
    {
        FileViewMode mode = this._tab?.ViewMode ?? FileViewMode.Details;
        if (mode == FileViewMode.Details)
        {
            return;
        }
        bool isList = mode == FileViewMode.List;
        String templateKey = mode switch
        {
            FileViewMode.LargeIcons => "LargeIconTemplate",
            FileViewMode.Tiles => "TileTemplate",
            _ => "SmallIconTemplate",
        };
        this.ItemsList.ItemTemplate = this.Resources[templateKey] as IDataTemplate;
        this.ItemsList.ItemsPanel = (this.Resources[isList ? "ColumnsPanel" : "RowsPanel"] as ITemplate<Panel?>)!;
        // The list view flows in columns, so it scrolls sideways like the list view of a desktop file manager.
        ScrollViewer.SetHorizontalScrollBarVisibility(this.ItemsList, isList ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(this.ItemsList, isList ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto);
    }

    /// <summary>
    /// Method that selects the remembered entries in the control that is now visible.
    /// </summary>
    private void RestoreSelection()
    {
        if (this._tab == null)
        {
            return;
        }
        List<FileListEntryViewModel> remembered = this._tab.SelectedEntries.ToList();
        this._restoring = true;
        try
        {
            if (this._tab.IsDetails)
            {
                this.DetailsGrid.SelectedItems.Clear();
                foreach (FileListEntryViewModel entry in remembered)
                {
                    this.DetailsGrid.SelectedItems.Add(entry);
                }
                return;
            }
            this.ItemsList.SelectedItems?.Clear();
            foreach (FileListEntryViewModel entry in remembered)
            {
                this.ItemsList.SelectedItems?.Add(entry);
            }
        }
        finally
        {
            this._restoring = false;
        }
    }

    /// <summary>
    /// Method that passes the selection of the details table to the view model.
    /// </summary>
    private void OnGridSelectionChanged(Object? sender, SelectionChangedEventArgs args)
    {
        if (this._restoring || this._tab == null || !this._tab.IsDetails)
        {
            return;
        }
        this._tab.SetSelection(this.DetailsGrid.SelectedItems.OfType<FileListEntryViewModel>());
    }

    /// <summary>
    /// Method that passes the selection of the icon list to the view model.
    /// </summary>
    private void OnListSelectionChanged(Object? sender, SelectionChangedEventArgs args)
    {
        if (this._restoring || this._tab == null || this._tab.IsDetails)
        {
            return;
        }
        IEnumerable<FileListEntryViewModel> selected = this.ItemsList.SelectedItems?.OfType<FileListEntryViewModel>() ?? [];
        this._tab.SetSelection(selected);
    }

    /// <summary>
    /// Method that opens the double clicked entry of the icon list.
    /// </summary>
    private void OnListDoubleTapped(Object? sender, TappedEventArgs args)
    {
        ListBoxItem? item = (args.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true);
        if (item?.DataContext == null)
        {
            return;
        }
        this.OnOpenItem(item.DataContext);
    }

    /// <summary>
    /// Method that opens a folder or downloads a file.
    /// </summary>
    private void OnOpenItem(Object item)
    {
        if (this._tab == null || item is not FileListEntryViewModel entry)
        {
            return;
        }
        this._tab.OpenEntry(entry);
    }

    /// <summary>
    /// Method that opens the selection with Enter before the table uses the key to move to the next row.
    /// </summary>
    private void OnContentKeyDown(Object? sender, KeyEventArgs args)
    {
        if (args.Key != Key.Enter || args.KeyModifiers != KeyModifiers.None || this._tab == null)
        {
            return;
        }
        if (this._tab.IsPropertiesOpen)
        {
            return;
        }
        args.Handled = true;
        this._tab.OnOpenCommand.Execute(null);
    }

    /// <summary>
    /// Method that closes the properties panel when the dimmed area around it is clicked.
    /// </summary>
    private void OnOverlayPressed(Object? sender, PointerPressedEventArgs args)
    {
        if (args.Source != this.PropertiesOverlay || this._tab == null)
        {
            return;
        }
        this._tab.OnClosePropertiesCommand.Execute(null);
    }

    private FileBrowserTabViewModel? _tab;
    private bool _restoring;
}
