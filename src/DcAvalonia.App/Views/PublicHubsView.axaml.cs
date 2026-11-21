using Avalonia.Controls;
using DcAvalonia.App.ViewModels;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows the public hub lists. A double click on a hub connects to it.
/// </summary>
public partial class PublicHubsView : UserControl
{
    /// <summary>
    /// Constructor that loads the XAML and attaches the table behaviors.
    /// </summary>
    public PublicHubsView()
    {
        this.InitializeComponent();
        DataGridHelper.Attach(this.HubsGrid, this.OnOpenRow);
    }

    /// <summary>
    /// Method that connects to the double clicked hub.
    /// </summary>
    private void OnOpenRow(Object item)
    {
        if (this.DataContext is not PublicHubsViewModel viewModel || item is not PublicHubRow row)
        {
            return;
        }
        viewModel.Connect(row);
    }
}
