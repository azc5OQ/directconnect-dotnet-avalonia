using Avalonia.Controls;
using Avalonia.Threading;
using DcAvalonia.App.ViewModels;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows a search. A double click on a result downloads it.
/// </summary>
public partial class SearchView : UserControl
{
    /// <summary>
    /// Constructor that loads the XAML and attaches the table behaviors.
    /// </summary>
    public SearchView()
    {
        this.InitializeComponent();
        DataGridHelper.Attach(this.ResultsGrid, this.OnOpenRow);
    }

    /// <summary>
    /// Method that focuses the search box of a new search.
    /// </summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (this.DataContext is not SearchViewModel viewModel || viewModel.Query != null)
        {
            return;
        }
        Dispatcher.UIThread.Post(() => this.QueryBox.Focus());
    }

    /// <summary>
    /// Method that downloads the double clicked result.
    /// </summary>
    private void OnOpenRow(Object item)
    {
        if (this.DataContext is not SearchViewModel viewModel || item is not SearchResultRowViewModel row)
        {
            return;
        }
        viewModel.Download(row);
    }
}
