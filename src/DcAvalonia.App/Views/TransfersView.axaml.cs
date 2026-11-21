using Avalonia.Controls;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows the running transfers.
/// </summary>
public partial class TransfersView : UserControl
{
    /// <summary>
    /// Constructor that loads the XAML and selects the row under the pointer on a right click.
    /// </summary>
    public TransfersView()
    {
        this.InitializeComponent();
        DataGridHelper.Attach(this.RowsGrid, null);
    }
}
