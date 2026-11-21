using Avalonia.Controls;
using DcAvalonia.App.ViewModels;
using DcAvalonia.Core.Settings;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows the favorite hubs. A double click on a favorite connects to it.
/// </summary>
public partial class FavoriteHubsView : UserControl
{
    /// <summary>
    /// Constructor that loads the XAML and attaches the table behaviors.
    /// </summary>
    public FavoriteHubsView()
    {
        this.InitializeComponent();
        DataGridHelper.Attach(this.FavoritesGrid, this.OnOpenRow);
        DataGridHelper.Attach(this.RecentGrid, this.OnOpenRecent);
    }

    /// <summary>
    /// Method that connects to the double clicked recent hub.
    /// </summary>
    private void OnOpenRecent(Object item)
    {
        if (this.DataContext is not FavoriteHubsViewModel viewModel || item is not RecentHub hub)
        {
            return;
        }
        viewModel.ConnectRecent(hub);
    }

    /// <summary>
    /// Method that connects to the double clicked favorite.
    /// </summary>
    private void OnOpenRow(Object item)
    {
        if (this.DataContext is not FavoriteHubsViewModel viewModel || item is not FavoriteHub favorite)
        {
            return;
        }
        viewModel.Connect(favorite);
    }
}
