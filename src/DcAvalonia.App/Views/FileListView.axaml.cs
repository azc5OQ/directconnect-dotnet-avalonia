using Avalonia.Controls;
using DcAvalonia.App.Services;
using DcAvalonia.App.ViewModels;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows a file list as an explorer with a folder tree and tabs.
/// </summary>
public partial class FileListView : UserControl
{
    private const Double TreeWidth = 260;

    /// <summary>
    /// Constructor that loads the XAML and listens for swap requests in rearrange mode.
    /// </summary>
    public FileListView()
    {
        this.InitializeComponent();

        // A right-click selects the folder under the pointer first, so the context menu acts on the folder that was clicked.
        this.FolderTree.AddHandler(PointerPressedEvent, this.OnTreePointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        this.AddHandler(SwapArea.SwapRequestedEvent, this.OnSwapRequested);
    }

    /// <summary>
    /// Method that applies the stored sides for the new view model.
    /// </summary>
    /// <summary>
    /// Method that selects the folder under the pointer when the right mouse button is pressed in the folder tree.
    /// </summary>
    private void OnTreePointerPressed(Object? sender, Avalonia.Input.PointerPressedEventArgs args)
    {
        bool isRightButton = args.GetCurrentPoint(this.FolderTree).Properties.IsRightButtonPressed;
        if (!isRightButton || args.Source is not Avalonia.StyledElement source)
        {
            return;
        }
        if (source.DataContext is FileListNodeViewModel node && this.DataContext is FileListViewModel viewModel)
        {
            viewModel.SelectedNode = node;
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        this.ApplySides();
    }

    /// <summary>
    /// Method that follows layout resets while the view is on screen.
    /// </summary>
    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LayoutService.LayoutReset += this.OnLayoutReset;
    }

    /// <summary>
    /// Method that stops following layout resets when the view leaves the window.
    /// </summary>
    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        LayoutService.LayoutReset -= this.OnLayoutReset;
    }

    /// <summary>
    /// Method that swaps the folder tree and the file table after a drag in rearrange mode.
    /// </summary>
    private void OnSwapRequested(Object? sender, SwapRequestedEventArgs args)
    {
        if (args.Group != "filelist" || this.DataContext is not FileListViewModel viewModel)
        {
            return;
        }
        args.Handled = true;
        viewModel.ToggleTreeSide();
        this.ApplySides();
    }

    /// <summary>
    /// Method that applies the stored sides after a layout reset.
    /// </summary>
    private void OnLayoutReset(Object? sender, EventArgs args)
    {
        this.ApplySides();
    }

    /// <summary>
    /// Method that places the folder tree and the tabs in the columns the setting names. The tree keeps its fixed width.
    /// </summary>
    private void ApplySides()
    {
        bool treeOnRight = (this.DataContext as FileListViewModel)?.TreeOnRight ?? false;
        Grid.SetColumn(this.FoldersArea, treeOnRight ? 2 : 0);
        Grid.SetColumn(this.FilesArea, treeOnRight ? 0 : 2);
        this.ListGrid.ColumnDefinitions[0].Width = treeOnRight ? new GridLength(1, GridUnitType.Star) : new GridLength(TreeWidth);
        this.ListGrid.ColumnDefinitions[2].Width = treeOnRight ? new GridLength(TreeWidth) : new GridLength(1, GridUnitType.Star);
    }
}
