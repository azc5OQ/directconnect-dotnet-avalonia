using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using DcAvalonia.App.ViewModels;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows the download queue and the files in the download folder. It passes the selected rows to the view model
/// and handles Ctrl+A (select all) and Delete (remove or delete the selection) on both tabs.
/// </summary>
public partial class QueueView : UserControl
{
    /// <summary>
    /// Constructor that loads the XAML and follows the selection of both tables.
    /// </summary>
    public QueueView()
    {
        this.InitializeComponent();
        DataGridHelper.Attach(this.QueueGrid, null);
        DataGridHelper.Attach(this.FilesGrid, null);
        this.QueueGrid.SelectionChanged += this.OnQueueSelectionChanged;
        this.FilesGrid.SelectionChanged += this.OnFilesSelectionChanged;

        // The handler runs before the tables, which use Ctrl+A and Delete for their own purposes or not at all.
        this.AddHandler(InputElement.KeyDownEvent, this.OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>
    /// Method that selects all rows of the shown table on Ctrl+A (Cmd+A on macOS) and removes or deletes the selection on Delete.
    /// Keys typed into a text box are left alone.
    /// </summary>
    private void OnPreviewKeyDown(Object? sender, KeyEventArgs args)
    {
        if (this.DataContext is not QueueViewModel viewModel || args.Source is TextBox)
        {
            return;
        }
        bool isQueueTab = viewModel.SelectedViewIndex == 0;
        bool hasCommandModifier = (args.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        if (args.Key == Key.A && hasCommandModifier)
        {
            DataGrid grid = isQueueTab ? this.QueueGrid : this.FilesGrid;
            grid.SelectAll();
            args.Handled = true;
            return;
        }
        if (args.Key != Key.Delete || args.KeyModifiers != KeyModifiers.None)
        {
            return;
        }
        if (isQueueTab)
        {
            viewModel.OnRemoveCommand.Execute(null);
        }
        else
        {
            viewModel.OnDeleteFilesCommand.Execute(null);
        }
        args.Handled = true;
    }

    /// <summary>
    /// Method that selects all rows of the queue table from its context menu.
    /// </summary>
    private void OnSelectAllQueueClick(Object? sender, RoutedEventArgs args)
    {
        this.QueueGrid.SelectAll();
    }

    /// <summary>
    /// Method that selects all rows of the files table from its context menu.
    /// </summary>
    private void OnSelectAllFilesClick(Object? sender, RoutedEventArgs args)
    {
        this.FilesGrid.SelectAll();
    }

    /// <summary>
    /// Method that passes the selected queue rows to the view model.
    /// </summary>
    private void OnQueueSelectionChanged(Object? sender, SelectionChangedEventArgs args)
    {
        if (this.DataContext is not QueueViewModel viewModel)
        {
            return;
        }
        viewModel.SetSelectedItems(this.QueueGrid.SelectedItems.OfType<QueueItemViewModel>());
    }

    /// <summary>
    /// Method that passes the selected files to the view model.
    /// </summary>
    private void OnFilesSelectionChanged(Object? sender, SelectionChangedEventArgs args)
    {
        if (this.DataContext is not QueueViewModel viewModel)
        {
            return;
        }
        viewModel.SetSelectedFiles(this.FilesGrid.SelectedItems.OfType<DownloadedFileViewModel>());
    }
}
