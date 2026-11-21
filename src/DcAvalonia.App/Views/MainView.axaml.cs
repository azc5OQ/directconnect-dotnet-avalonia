using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using DcAvalonia.App.ViewModels;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows the whole interface: sidebar, pages, transfers panel, status bar and the overlays.
/// The desktop window hosts it, and on Android it fills the screen. The code places the swappable areas into their slots and sizes the slots.
/// </summary>
public partial class MainView : UserControl
{
    /// <summary>
    /// Constructor that loads the XAML and listens for swap requests of the main areas.
    /// </summary>
    public MainView()
    {
        this.InitializeComponent();
        this.AddHandler(SwapArea.SwapRequestedEvent, this.OnSwapRequested);
    }

    /// <summary>
    /// Method that keeps the current pixel sizes of the left column and the bottom row, which the splitters change.
    /// </summary>
    public void RememberSlotSizes()
    {
        GridLength left = this.RootGrid.ColumnDefinitions[0].Width;
        if (left.IsAbsolute && left.Value > 40)
        {
            this._leftWidth = left.Value;
        }
        GridLength bottom = this.ContentGrid.RowDefinitions[2].Height;
        if (bottom.IsAbsolute && bottom.Value > 40)
        {
            this._bottomHeight = bottom.Value;
        }
    }

    /// <summary>
    /// Method that follows the view model and applies the stored layout.
    /// </summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (this._viewModel != null)
        {
            this._viewModel.PropertyChanged -= this.OnViewModelPropertyChanged;
        }
        this._viewModel = this.DataContext as MainWindowViewModel;
        if (this._viewModel == null)
        {
            return;
        }
        this._viewModel.PropertyChanged += this.OnViewModelPropertyChanged;
        this._leftWidth = this._viewModel.SidebarWidth;
        this._bottomHeight = this._viewModel.BottomPanelHeight;
        this.ApplyLayout(this._viewModel);
    }

    /// <summary>
    /// Method that reacts to view model changes that need code.
    /// </summary>
    private void OnViewModelPropertyChanged(Object? sender, PropertyChangedEventArgs args)
    {
        if (sender is not MainWindowViewModel viewModel)
        {
            return;
        }
        bool isLayoutChange = args.PropertyName == nameof(MainWindowViewModel.IsTransfersOpen) || args.PropertyName == nameof(MainWindowViewModel.MainLayoutOrder);
        if (isLayoutChange)
        {
            this.ApplyLayout(viewModel);
            return;
        }
        bool isQuickConnect = args.PropertyName == nameof(MainWindowViewModel.IsQuickConnectOpen) && viewModel.IsQuickConnectOpen;
        if (isQuickConnect)
        {
            Dispatcher.UIThread.Post(() => this.QuickConnectBox.Focus());
        }
    }

    /// <summary>
    /// Method that swaps two main areas after a drag in rearrange mode.
    /// </summary>
    private void OnSwapRequested(Object? sender, SwapRequestedEventArgs args)
    {
        if (args.Group != "main" || this.DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }
        args.Handled = true;
        this.RememberSlotSizes();
        viewModel.SwapMainAreas(args.SourceName, args.TargetName);
    }

    /// <summary>
    /// Method that puts each main area into the slot the layout names and sizes the slots.
    /// The slot holding the transfers area collapses while the transfers panel is hidden.
    /// </summary>
    private void ApplyLayout(MainWindowViewModel viewModel)
    {
        this.RememberSlotSizes();
        Dictionary<String, Control> areas = new()
        {
            ["Navigation"] = this.NavigationArea,
            ["Pages"] = this.PagesArea,
            ["Transfers"] = this.TransfersArea,
        };
        Border[] slots = [this.SlotLeft, this.SlotTop, this.SlotBottom];
        IReadOnlyList<String> order = viewModel.MainLayoutOrder;
        foreach (Border slot in slots)
        {
            slot.Child = null;
        }
        for (Int32 index = 0; index < slots.Length; index++)
        {
            slots[index].Child = areas[order[index]];
        }
        Int32 transfersSlot = order
            .ToList()
            .IndexOf("Transfers");
        bool hideTransfers = !viewModel.IsTransfersOpen;
        bool hideLeft = hideTransfers && transfersSlot == 0;
        this.RootGrid.ColumnDefinitions[0].Width = hideLeft ? new GridLength(0) : new GridLength(this._leftWidth);
        this.SideSplitter.IsVisible = !hideLeft;
        RowDefinition top = this.ContentGrid.RowDefinitions[0];
        RowDefinition bottom = this.ContentGrid.RowDefinitions[2];
        top.Height = new GridLength(1, GridUnitType.Star);
        bottom.Height = new GridLength(this._bottomHeight);
        this.TransfersSplitter.IsVisible = true;
        if (hideTransfers && transfersSlot == 1)
        {
            top.Height = new GridLength(0);
            bottom.Height = new GridLength(1, GridUnitType.Star);
            this.TransfersSplitter.IsVisible = false;
        }
        if (hideTransfers && transfersSlot == 2)
        {
            bottom.Height = new GridLength(0);
            this.TransfersSplitter.IsVisible = false;
        }
    }

    /// <summary>
    /// Width of the left slot in pixels, as the splitter left it.
    /// </summary>
    public Double LeftWidth => this._leftWidth;

    /// <summary>
    /// Height of the bottom slot in pixels, as the splitter left it.
    /// </summary>
    public Double BottomHeight => this._bottomHeight;

    private MainWindowViewModel? _viewModel;
    private Double _leftWidth = 248;
    private Double _bottomHeight = 180;
}
