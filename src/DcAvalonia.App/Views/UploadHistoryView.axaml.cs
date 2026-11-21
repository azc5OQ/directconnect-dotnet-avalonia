using Avalonia.Controls;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows the speed graph and the upload history tables.
/// </summary>
public partial class UploadHistoryView : UserControl
{
    /// <summary>
    /// Constructor that loads the XAML and lets a right click select the row before the context menu opens.
    /// </summary>
    public UploadHistoryView()
    {
        this.InitializeComponent();
        DataGridHelper.Attach(this.RequestsGrid, null);
        DataGridHelper.Attach(this.FilesGrid, null);
        DataGridHelper.Attach(this.UsersGrid, null);
    }
}
