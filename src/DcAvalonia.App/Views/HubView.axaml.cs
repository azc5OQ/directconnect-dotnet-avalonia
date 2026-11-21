using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DcAvalonia.App.Services;
using DcAvalonia.App.ViewModels;

namespace DcAvalonia.App.Views;

/// <summary>
/// Class that shows a hub. The code handles Tab nick completion, keeps the chat scrolled to the newest line and opens private chats on double click.
/// </summary>
public partial class HubView : UserControl
{
    /// <summary>
    /// Constructor that loads the XAML and attaches the keyboard and table handlers.
    /// </summary>
    public HubView()
    {
        this.InitializeComponent();
        ChatSelection.Attach(this.ChatList);
        this.InputBox.AddHandler(InputElement.KeyDownEvent, this.OnInputKeyDown, RoutingStrategies.Tunnel);
        DataGridHelper.Attach(this.PeersGrid, this.OnOpenPeer);
        this.AddHandler(SwapArea.SwapRequestedEvent, this.OnSwapRequested);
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
        this._viewModel = this.DataContext as HubViewModel;
        if (this._viewModel == null)
        {
            return;
        }
        this._viewModel.Messages.CollectionChanged += this.OnMessagesChanged;
        ChatScroller.ScrollToEndLater(this.ChatList, true);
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
    /// Method that stops following the message list when the view leaves the window.
    /// </summary>
    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        LayoutService.LayoutReset -= this.OnLayoutReset;
        if (this._viewModel == null)
        {
            return;
        }
        this._viewModel.Messages.CollectionChanged -= this.OnMessagesChanged;
        this._viewModel = null;
    }

    /// <summary>
    /// Method that swaps chat and user list after a drag in rearrange mode.
    /// </summary>
    private void OnSwapRequested(Object? sender, SwapRequestedEventArgs args)
    {
        if (args.Group != "hub" || this._viewModel == null)
        {
            return;
        }
        args.Handled = true;
        this._viewModel.ToggleUsersSide();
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
    /// Method that places the chat and the user list in the columns the setting names. The user list keeps its fixed width.
    /// </summary>
    private void ApplySides()
    {
        bool usersOnLeft = this._viewModel?.UsersOnLeft ?? false;
        Grid.SetColumn(this.UsersArea, usersOnLeft ? 0 : 2);
        Grid.SetColumn(this.ChatArea, usersOnLeft ? 2 : 0);
        this.HubGrid.ColumnDefinitions[0].Width = usersOnLeft ? new GridLength(340) : new GridLength(1, GridUnitType.Star);
        this.HubGrid.ColumnDefinitions[2].Width = usersOnLeft ? new GridLength(1, GridUnitType.Star) : new GridLength(340);
    }

    /// <summary>
    /// Method that scrolls to a new line when the chat was already at the bottom.
    /// </summary>
    private void OnMessagesChanged(Object? sender, NotifyCollectionChangedEventArgs args)
    {
        if (args.Action != NotifyCollectionChangedAction.Add)
        {
            return;
        }
        ChatScroller.ScrollToEndLater(this.ChatList, false);
    }

    /// <summary>
    /// Method that completes the nick before the caret when Tab is pressed.
    /// </summary>
    private void OnInputKeyDown(Object? sender, KeyEventArgs args)
    {
        if (args.Key != Key.Tab || this._viewModel == null)
        {
            return;
        }
        String text = this.InputBox.Text ?? String.Empty;
        (String Text, Int32 Caret)? completion = this._viewModel.CompleteNick(text, this.InputBox.CaretIndex);
        args.Handled = true;
        if (completion == null)
        {
            return;
        }
        this._viewModel.InputText = completion.Value.Text;
        Int32 caret = completion.Value.Caret;
        Dispatcher.UIThread.Post(() => this.InputBox.CaretIndex = caret);
    }

    /// <summary>
    /// Method that opens a private chat with the double clicked peer.
    /// </summary>
    private void OnOpenPeer(Object item)
    {
        if (this._viewModel == null || item is not PeerViewModel peer)
        {
            return;
        }
        this._viewModel.OpenPrivate(peer);
    }

    private HubViewModel? _viewModel;
}
