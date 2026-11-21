using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using DcAvalonia.App.ViewModels;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows the shared folders. Folders dropped on the view are added to the share.
/// </summary>
public partial class ShareView : UserControl
{
    /// <summary>
    /// Constructor that loads the XAML and accepts dropped folders.
    /// </summary>
    public ShareView()
    {
        this.InitializeComponent();
        DragDrop.AddDropHandler(this, this.OnDrop);
    }

    /// <summary>
    /// Method that adds dropped folders to the share.
    /// </summary>
    private void OnDrop(Object? sender, DragEventArgs args)
    {
        if (this.DataContext is not ShareViewModel viewModel)
        {
            return;
        }
        IStorageItem[]? items = args.DataTransfer.TryGetFiles();
        if (items == null)
        {
            return;
        }
        List<String> paths = [];
        foreach (IStorageItem item in items)
        {
            String? path = item.TryGetLocalPath();
            if (item is not IStorageFolder || path == null)
            {
                continue;
            }
            paths.Add(path);
        }
        viewModel.RequestShare(paths);
    }
}
