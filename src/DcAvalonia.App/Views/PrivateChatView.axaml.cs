using System.Collections.Specialized;
using Avalonia.Controls;
using DcAvalonia.App.ViewModels;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows a private conversation and keeps it scrolled to the newest line.
/// </summary>
public partial class PrivateChatView : UserControl
{
    /// <summary>
    /// Constructor that loads the XAML.
    /// </summary>
    public PrivateChatView()
    {
        this.InitializeComponent();
        ChatSelection.Attach(this.ChatList);
    }

    /// <summary>
    /// Method that follows the message list of the new view model.
    /// </summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (this._viewModel != null)
        {
            this._viewModel.Messages.CollectionChanged -= this.OnMessagesChanged;
        }
        this._viewModel = this.DataContext as PrivateChatViewModel;
        if (this._viewModel == null)
        {
            return;
        }
        this._viewModel.Messages.CollectionChanged += this.OnMessagesChanged;
        ChatScroller.ScrollToEndLater(this.ChatList, true);
        this.InputBox.Focus();
    }

    /// <summary>
    /// Method that stops following the message list when the view leaves the window.
    /// </summary>
    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (this._viewModel == null)
        {
            return;
        }
        this._viewModel.Messages.CollectionChanged -= this.OnMessagesChanged;
        this._viewModel = null;
    }

    /// <summary>
    /// Method that scrolls to a new line.
    /// </summary>
    private void OnMessagesChanged(Object? sender, NotifyCollectionChangedEventArgs args)
    {
        if (args.Action != NotifyCollectionChangedAction.Add)
        {
            return;
        }
        ChatScroller.ScrollToEndLater(this.ChatList, false);
    }

    private PrivateChatViewModel? _viewModel;
}
