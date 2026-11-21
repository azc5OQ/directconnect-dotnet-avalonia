using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Chat;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows a private conversation with one user on one hub.
/// </summary>
public sealed class PrivateChatViewModel : PageViewModel
{
    /// <summary>
    /// Constructor that stores the hub page and the user.
    /// </summary>
    public PrivateChatViewModel(MainWindowViewModel shell, HubViewModel hubPage, HubUser user) : base(shell, user.Nick, "IconChat", true)
    {
        this._hubPage = hubPage;
        this._nick = user.Nick;
        this._cid = user.Cid;
        this.Key = MakeKey(hubPage.Hub, user);
        this.Subtitle = $"{user.Nick} on {hubPage.Hub.Name}";
        this.OnSendCommand = new(this.OnSendAsync);
        this.OnBrowseFilesCommand = new(this.OnBrowseFiles);
        this.Status = PageStatus.Online;
        PeerChatManager peerChats = shell.Client.PeerChats;
        (PeerChatState State, String Reason) state = peerChats.GetState(hubPage.Hub, user);
        this._transportText = this.DescribeTransport(state.State, state.Reason);
        peerChats.StateChanged += this.OnPeerChatStateChanged;
        this.OpenDirectConnection();
    }

    /// <summary>
    /// Method that builds the key of a conversation from the hub address and the user.
    /// </summary>
    public static String MakeKey(IHub hub, HubUser user)
    {
        String userId = user.Cid.Length > 0 ? user.Cid : user.Nick;
        return $"{hub.Address}|{userId}";
    }

    /// <summary>
    /// Method that adds a received message.
    /// </summary>
    public void AddMessage(ChatMessage message)
    {
        this.Messages.Add(new ChatLineViewModel(message, false));
        this.MarkUnread(true);
        this.RefreshOnline();
    }

    /// <summary>
    /// Method that refreshes the online dot when the page is shown.
    /// </summary>
    public override void OnActivated()
    {
        base.OnActivated();
        this.RefreshOnline();
        this.OpenDirectConnection();
    }

    /// <summary>
    /// Method that stops listening for state changes and closes the direct connection when the page is closed.
    /// </summary>
    public override void OnClosed()
    {
        base.OnClosed();
        PeerChatManager peerChats = this.Shell.Client.PeerChats;
        peerChats.StateChanged -= this.OnPeerChatStateChanged;
        HubUser? user = this.FindUser();
        if (user != null)
        {
            peerChats.Close(this._hubPage.Hub, user);
        }
    }

    /// <summary>
    /// Method that sends the input line and shows it in the conversation.
    /// </summary>
    private async Task OnSendAsync()
    {
        String text = this.InputText.Trim();
        if (text.Length == 0)
        {
            return;
        }
        HubUser? user = this.FindUser();
        if (user == null)
        {
            this.Shell.ShowNotice($"{this._nick} is offline.", true);
            this.RefreshOnline();
            return;
        }
        try
        {
            this.InputText = String.Empty;
            await this.Shell.Client.PeerChats.SendAsync(this._hubPage.Hub, user, text);
            bool isAction = text.StartsWith("/me ", StringComparison.Ordinal);
            ChatMessage message = new()
            {
                Nick = this._hubPage.Hub.OwnNick,
                Text = isAction ? text.Substring(4) : text,
                Kind = isAction ? ChatMessageKind.Action : ChatMessageKind.Chat,
                IsSelf = true,
            };
            this.Messages.Add(new ChatLineViewModel(message, false));
        }
        catch (Exception exception)
        {
            AppLog.Error("Sending a private message failed", exception);
            this.Shell.ShowNotice($"Sending failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that requests the file list of the user.
    /// </summary>
    private void OnBrowseFiles()
    {
        HubUser? user = this.FindUser();
        if (user == null)
        {
            this.Shell.ShowNotice($"{this._nick} is offline.", true);
            return;
        }
        this.Shell.RequestFileList(this._hubPage.Hub, user);
    }

    /// <summary>
    /// Method that asks for a direct encrypted connection with the user when both clients support it.
    /// PeerChatManager sends no second request while one is open or asked for.
    /// </summary>
    private void OpenDirectConnection()
    {
        HubUser? user = this.FindUser();
        if (user != null)
        {
            _ = this.Shell.Client.PeerChats.OpenAsync(this._hubPage.Hub, user);
        }
    }

    /// <summary>
    /// Method that shows the new way messages go when the state of this conversation changed. The event can come from any thread.
    /// </summary>
    private void OnPeerChatStateChanged(Object? sender, PeerChatStateChangedEventArgs args)
    {
        if (args.Key != this.Key)
        {
            return;
        }
        String text = this.DescribeTransport(args.State, args.Reason);
        UiDispatcher.Post(() => this.TransportText = text);
    }

    /// <summary>
    /// Method that returns the sentence shown under the title about the way messages go.
    /// </summary>
    private String DescribeTransport(PeerChatState state, String reason)
    {
        if (state == PeerChatState.Direct)
        {
            return $"Messages go directly to {this._nick} over an encrypted connection. The hub does not see them.";
        }
        if (state == PeerChatState.Connecting)
        {
            return $"Opening a direct encrypted connection to {this._nick}. Messages go through the hub until it is open.";
        }
        return reason.Length > 0 ? $"Messages go through the hub. {reason}" : "Messages go through the hub.";
    }

    /// <summary>
    /// Method that finds the user on the hub.
    /// </summary>
    private HubUser? FindUser()
    {
        return this._cid.Length > 0 ? this._hubPage.Hub.FindUserByCid(this._cid) : this._hubPage.Hub.FindUserByNick(this._nick);
    }

    /// <summary>
    /// Method that sets the dot from the online state of the user.
    /// </summary>
    private void RefreshOnline()
    {
        bool online = this._hubPage.IsUserOnline(this._nick, this._cid);
        this.Status = online ? PageStatus.Online : PageStatus.Offline;
    }

    /// <summary>
    /// Command to send the input line.
    /// </summary>
    public AsyncRelayCommand OnSendCommand { get; }

    /// <summary>
    /// Command to browse the files of the user.
    /// </summary>
    public RelayCommand OnBrowseFilesCommand { get; }

    /// <summary>
    /// Key of the conversation.
    /// </summary>
    public String Key { get; }

    /// <summary>
    /// Messages of the conversation.
    /// </summary>
    public ObservableCollection<ChatLineViewModel> Messages { get; } = [];

    /// <summary>
    /// Sentence about the way messages go: directly over an encrypted connection, or through the hub and why.
    /// </summary>
    public String TransportText
    {
        get => this._transportText;
        private set => this.SetProperty(ref this._transportText, value);
    }

    /// <summary>
    /// Text in the input box.
    /// </summary>
    public String InputText
    {
        get => this._inputText;
        set => this.SetProperty(ref this._inputText, value ?? String.Empty);
    }

    private readonly HubViewModel _hubPage;
    private readonly String _nick;
    private readonly String _cid;
    private String _inputText = String.Empty;
    private String _transportText;
}
