using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Collections;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Settings;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows one hub: chat, peer list, topic and connection state.
/// User list changes are collected and applied four times per second, so large hubs do not flood the UI thread.
/// </summary>
public sealed class HubViewModel : PageViewModel
{
    private const Int32 MaxChatLines = 2000;

    /// <summary>
    /// Constructor that subscribes to the hub events and starts the flush timer.
    /// </summary>
    public HubViewModel(MainWindowViewModel shell, IHub hub) : base(shell, hub.Name, "IconHub", true)
    {
        this.Hub = hub;
        this.PeersView = new DataGridCollectionView(this._peers)
        {
            Filter = this.FilterPeer,
        };
        this.PeersView.SortDescriptions.Add(DataGridSortDescription.FromPath(nameof(PeerViewModel.SortKey)));
        this.OnSendCommand = new(this.OnSendAsync);
        this.OnReconnectCommand = new(this.OnReconnectAsync);
        this.OnDisconnectCommand = new(this.OnDisconnectAsync);
        this.OnAddFavoriteCommand = new(this.OnAddFavorite);
        this.OnSubmitPasswordCommand = new(this.OnSubmitPasswordAsync);
        this.OnOpenPrivateCommand = new(this.OnOpenPrivate);
        this.OnBrowseFilesCommand = new(this.OnBrowseFiles);
        this.OnCopyNickCommand = new(this.OnCopyNickAsync);
        this.OnViewUserInfoCommand = new(this.OnViewUserInfo);
        this.OnViewHubInfoCommand = new(this.OnViewHubInfo);
        this.OnCopyAddressCommand = new(this.OnCopyAddressAsync);
        this.OnAllowPeerCommand = new(this.OnAllowPeer);
        this.OnRemoveAllowedPeerCommand = new(this.OnRemoveAllowedPeer);
        this.OnBlockPeerCommand = new(this.OnBlockPeer);
        this.OnUnblockPeerCommand = new(this.OnUnblockPeer);
        this.OnOpenMagnetCommand = new(this.OnOpenMagnet);
        this._selectedEncoding = EncodingOption.Find(EncodingOption.All, hub.EncodingSetting);
        this._encodingText = hub.EncodingName;
        hub.ChatReceived += this.OnChatReceived;
        hub.PrivateReceived += this.OnPrivateReceived;
        hub.UserUpdated += this.OnUserUpdated;
        hub.UserLeft += this.OnUserLeft;
        hub.UsersCleared += this.OnUsersCleared;
        hub.StateChanged += this.OnStateChanged;
        hub.InfoChanged += this.OnInfoChanged;
        hub.PasswordRequested += this.OnPasswordRequested;
        hub.UserCommandsChanged += this.OnUserCommandsChanged;
        GeoService.Changed += this.OnGeoChanged;
        shell.Client.Access.Changed += this.OnAccessChanged;
        shell.Client.Transfers.TransferAdded += this.OnTransfersChanged;
        shell.Client.Transfers.TransferRemoved += this.OnTransfersChanged;
        this._flushTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, this.OnFlushTimer);
        this._flushTimer.Start();
        this.UpdateState();
    }

    /// <summary>
    /// Method that completes the nick before the caret, used by the Tab key in the input box.
    /// It returns the new text and the new caret position, or null when no nick matches.
    /// </summary>
    public (String Text, Int32 Caret)? CompleteNick(String text, Int32 caret)
    {
        Int32 safeCaret = Math.Clamp(caret, 0, text.Length);
        Int32 start = text.LastIndexOf(' ', Math.Max(0, safeCaret - 1)) + 1;
        String prefix = text.Substring(start, safeCaret - start);
        if (prefix.Length == 0)
        {
            return null;
        }
        PeerViewModel? match = this._peers
            .Where(peer => peer.Nick.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(peer => peer.Nick.Length)
            .FirstOrDefault();
        if (match == null)
        {
            return null;
        }
        String suffix = start == 0 ? ": " : " ";
        String completed = $"{text.Substring(0, start)}{match.Nick}{suffix}{text.Substring(safeCaret)}";
        return (completed, start + match.Nick.Length + suffix.Length);
    }

    /// <summary>
    /// Method that opens a private chat with a peer, used by the double click in the peer list.
    /// </summary>
    public void OpenPrivate(PeerViewModel peer)
    {
        if (peer.User.IsSelf)
        {
            return;
        }
        this.Shell.OpenPrivateChat(this, peer.User, true);
    }

    /// <summary>
    /// Method that finds a peer row by key, used by private chats to show the online state.
    /// </summary>
    public bool IsUserOnline(String nick, String cid)
    {
        HubUser? user = cid.Length > 0 ? this.Hub.FindUserByCid(cid) : this.Hub.FindUserByNick(nick);
        return user != null;
    }

    /// <summary>
    /// Method that moves the user list to the other side of the chat and stores the choice.
    /// </summary>
    public void ToggleUsersSide()
    {
        this.Shell.Client.Settings.HubUsersOnLeft = !this.Shell.Client.Settings.HubUsersOnLeft;
        this.Shell.Client.SaveSettings();
    }

    /// <summary>
    /// Method that unsubscribes from the hub after the page was closed.
    /// </summary>
    public override void OnClosed()
    {
        this._flushTimer.Stop();
        this.Hub.ChatReceived -= this.OnChatReceived;
        this.Hub.PrivateReceived -= this.OnPrivateReceived;
        this.Hub.UserUpdated -= this.OnUserUpdated;
        this.Hub.UserLeft -= this.OnUserLeft;
        this.Hub.UsersCleared -= this.OnUsersCleared;
        this.Hub.StateChanged -= this.OnStateChanged;
        this.Hub.InfoChanged -= this.OnInfoChanged;
        this.Hub.PasswordRequested -= this.OnPasswordRequested;
        this.Hub.UserCommandsChanged -= this.OnUserCommandsChanged;
        GeoService.Changed -= this.OnGeoChanged;
        this.Shell.Client.Access.Changed -= this.OnAccessChanged;
        this.Shell.Client.Transfers.TransferAdded -= this.OnTransfersChanged;
        this.Shell.Client.Transfers.TransferRemoved -= this.OnTransfersChanged;
    }

    /// <summary>
    /// Method that refreshes the transfer markers when a transfer started or ended. The tracker raises it on a network thread.
    /// </summary>
    private void OnTransfersChanged(Object? sender, Transfer transfer)
    {
        UiDispatcher.Post(this.RefreshTransferMarkers);
    }

    /// <summary>
    /// Method that collects the users of this hub with running transfers and updates the markers of all peers.
    /// </summary>
    private void RefreshTransferMarkers()
    {
        this._uploadKeys.Clear();
        this._downloadKeys.Clear();
        foreach (Transfer transfer in this.Shell.Client.Transfers.GetAll())
        {
            bool onThisHub = String.Equals(transfer.HubAddress, this.Hub.Address, StringComparison.OrdinalIgnoreCase);
            if (!onThisHub)
            {
                continue;
            }
            String key = HubViewModel.GetTransferKey(transfer.Cid, transfer.Nick);
            HashSet<String> keys = transfer.Direction == TransferDirection.Upload ? this._uploadKeys : this._downloadKeys;
            keys.Add(key);
        }
        foreach (PeerViewModel peer in this._peers)
        {
            this.UpdatePeerTransfers(peer);
        }
    }

    /// <summary>
    /// Method that sets the transfer markers of one peer from the collected users.
    /// </summary>
    private void UpdatePeerTransfers(PeerViewModel peer)
    {
        String key = HubViewModel.GetTransferKey(peer.User.Cid, peer.User.Nick);
        bool downloadsFromYou = this._uploadKeys.Contains(key);
        bool uploadsToYou = this._downloadKeys.Contains(key);
        peer.SetTransfers(downloadsFromYou, uploadsToYou);
    }

    /// <summary>
    /// Method that names a user for matching transfers: by CID on ADC hubs, by nick on NMDC hubs.
    /// </summary>
    private static String GetTransferKey(String cid, String nick)
    {
        return cid.Length > 0 ? $"cid:{cid}" : $"nick:{nick.ToLowerInvariant()}";
    }

    /// <summary>
    /// Method that updates the blocked and allowed markers of all peers, for example after the access mode changed.
    /// </summary>
    public void RefreshAccess()
    {
        foreach (PeerViewModel peer in this._peers)
        {
            this.UpdatePeerAccess(peer);
        }
        this.OnPropertyChanged(nameof(this.IsSelectedPeerBlocked));
        this.OnPropertyChanged(nameof(this.IsSelectedPeerAllowed));
    }

    /// <summary>
    /// Method that refreshes the markers when the access lists changed. Refused requests raise it on a network thread.
    /// </summary>
    private void OnAccessChanged(Object? sender, EventArgs args)
    {
        UiDispatcher.Post(this.RefreshAccess);
    }

    /// <summary>
    /// Method that sets the blocked and allowed markers of one peer.
    /// </summary>
    private void UpdatePeerAccess(PeerViewModel peer)
    {
        HubUser user = peer.User;
        AccessEntry? blocked = this.Shell.Client.Access.FindBlocked(this.Hub.Address, user.Nick, user.Cid, user.Ip);
        AccessEntry? allowed = this.Shell.Client.Access.FindAllowed(this.Hub.Address, user.Nick, user.Cid);
        bool showAllowed = allowed != null && this.Shell.Client.Settings.AllowedUsersOnly;
        peer.SetAccess(blocked != null, showAllowed);
    }

    /// <summary>
    /// Method that puts the selected peer on the allowed list.
    /// </summary>
    private void OnAllowPeer()
    {
        PeerViewModel? peer = this.SelectedPeer;
        if (peer == null || peer.User.IsSelf)
        {
            return;
        }
        this.Shell.AllowUser(AccessEntries.FromHubUser(this.Hub, peer.User));
    }

    /// <summary>
    /// Method that removes the selected peer from the allowed list.
    /// </summary>
    private void OnRemoveAllowedPeer()
    {
        PeerViewModel? peer = this.SelectedPeer;
        if (peer == null)
        {
            return;
        }
        AccessEntry? entry = this.Shell.Client.Access.FindAllowed(this.Hub.Address, peer.User.Nick, peer.User.Cid);
        if (entry == null)
        {
            return;
        }
        this.Shell.RemoveAccessEntry(entry);
    }

    /// <summary>
    /// Method that asks how the selected peer is blocked.
    /// </summary>
    private void OnBlockPeer()
    {
        PeerViewModel? peer = this.SelectedPeer;
        if (peer == null || peer.User.IsSelf)
        {
            return;
        }
        this.Shell.OpenBlockDialog(AccessEntries.FromHubUser(this.Hub, peer.User));
    }

    /// <summary>
    /// Method that removes the block of the selected peer.
    /// </summary>
    private void OnUnblockPeer()
    {
        PeerViewModel? peer = this.SelectedPeer;
        if (peer == null)
        {
            return;
        }
        AccessEntry? entry = this.Shell.Client.Access.FindBlocked(this.Hub.Address, peer.User.Nick, peer.User.Cid, peer.User.Ip);
        if (entry == null)
        {
            return;
        }
        this.Shell.RemoveAccessEntry(entry);
    }

    /// <summary>
    /// Method that updates the flags when flags were turned on or off or another country database is in use.
    /// </summary>
    private void OnGeoChanged(Object? sender, EventArgs args)
    {
        foreach (PeerViewModel peer in this._peers)
        {
            peer.UpdateCountry();
        }
    }

    /// <summary>
    /// Method that sends the input line. Lines that start with /me are actions.
    /// </summary>
    private async Task OnSendAsync()
    {
        String text = this.InputText.Trim();
        if (text.Length == 0)
        {
            return;
        }
        try
        {
            this.InputText = String.Empty;
            await this.Hub.SendChatAsync(text);
        }
        catch (Exception exception)
        {
            AppLog.Error("Sending chat failed", exception);
            this.Shell.ShowNotice($"Sending failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that disconnects and connects again.
    /// </summary>
    private async Task OnReconnectAsync()
    {
        try
        {
            await this.Hub.DisconnectAsync();
            await this.Hub.ConnectAsync();
        }
        catch (Exception exception)
        {
            AppLog.Error("Reconnecting failed", exception);
            this.Shell.ShowNotice($"Reconnecting failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that disconnects without closing the page.
    /// </summary>
    private async Task OnDisconnectAsync()
    {
        try
        {
            await this.Hub.DisconnectAsync();
        }
        catch (Exception exception)
        {
            AppLog.Error("Disconnecting failed", exception);
            this.Shell.ShowNotice($"Disconnecting failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that adds the hub to the favorites.
    /// </summary>
    private void OnAddFavorite()
    {
        try
        {
            FavoriteHub favorite = this.Shell.Client.Favorites.Find(this.Hub.Address) ?? new FavoriteHub();
            favorite.Name = this.Hub.Name;
            favorite.Address = this.Hub.Address;
            favorite.Description = this.Hub.Topic;
            this.Shell.Client.Favorites.AddOrUpdate(favorite);
            this.Shell.ShowNotice($"{this.Hub.Name} was added to the favorites.", false);
        }
        catch (Exception exception)
        {
            AppLog.Error("Adding a favorite failed", exception);
            this.Shell.ShowNotice($"Adding the favorite failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that sends the typed password.
    /// </summary>
    private async Task OnSubmitPasswordAsync()
    {
        String password = this.PasswordText;
        if (password.Length == 0)
        {
            return;
        }
        try
        {
            this.IsPasswordRequested = false;
            this.PasswordText = String.Empty;
            await this.Hub.SubmitPasswordAsync(password);
        }
        catch (Exception exception)
        {
            AppLog.Error("Sending the password failed", exception);
            this.Shell.ShowNotice($"Sending the password failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that opens a private chat with the selected peer.
    /// </summary>
    private void OnOpenPrivate()
    {
        PeerViewModel? peer = this.SelectedPeer;
        if (peer == null)
        {
            return;
        }
        this.OpenPrivate(peer);
    }

    /// <summary>
    /// Method that requests the file list of the selected peer.
    /// </summary>
    private void OnBrowseFiles()
    {
        PeerViewModel? peer = this.SelectedPeer;
        if (peer == null || peer.User.IsSelf)
        {
            return;
        }
        this.Shell.RequestFileList(this.Hub, peer.User);
    }

    /// <summary>
    /// Method that copies the nick of the selected peer.
    /// </summary>
    private async Task OnCopyNickAsync()
    {
        PeerViewModel? peer = this.SelectedPeer;
        if (peer == null)
        {
            return;
        }
        await StorageService.CopyTextAsync(peer.Nick);
    }

    /// <summary>
    /// Method that shows what the hub sent about the selected user.
    /// </summary>
    private void OnViewUserInfo()
    {
        PeerViewModel? peer = this.SelectedPeer;
        if (peer == null)
        {
            return;
        }
        HubUser user = peer.User;
        String country = user.KnownAddress.Length > 0 ? GeoService.Find(user.KnownAddress)?.Name ?? String.Empty : String.Empty;
        String role = user.IsOperator ? "Operator" : String.Empty;
        role = user.IsBot ? (role.Length > 0 ? $"{role}, bot" : "Bot") : role;
        this.Shell.InfoDialog.Open(user.Nick,
        [
            ("Description", user.Description),
            ("Client", user.Client),
            ("Role", role),
            ("Mode", user.IsActive ? "Active" : "Passive"),
            ("Presence", user.IsAway ? "Away" : "Present"),
            ("Share", ByteSize.Format(user.ShareSize)),
            ("Shared files", user.SharedFiles > 0 ? user.SharedFiles.ToString(CultureInfo.InvariantCulture) : String.Empty),
            ("Upload slots", user.Slots > 0 ? user.Slots.ToString(CultureInfo.InvariantCulture) : String.Empty),
            ("Free slots", user.FreeSlots >= 0 ? user.FreeSlots.ToString(CultureInfo.InvariantCulture) : String.Empty),
            ("Connection", user.Connection),
            ("E-mail", user.Email),
            ("IP address", user.KnownAddress.Length > 0 ? user.Ip : "Not known. See Help, A user has no country flag."),
            ("IPv6 address", user.Ip6),
            ("Country", country),
            ("Encrypted connections", user.SupportsTls ? "Supported" : "Not announced"),
            ("Client ID (CID)", user.Cid),
            ("Hub", this.Hub.Name),
        ]);
    }

    /// <summary>
    /// Method that shows the details of this hub.
    /// </summary>
    private void OnViewHubInfo()
    {
        String role = this.Hub.IsOperator ? "Operator" : this.Hub.IsRegistered ? "Registered user" : "User";
        this.Shell.InfoDialog.Open(this.Hub.Name,
        [
            ("Address", this.Hub.Address),
            ("Protocol", this.Hub.IsAdc ? "ADC" : "NMDC"),
            ("State", this.Hub.State.ToString()),
            ("Topic", this.Hub.Topic),
            ("Users", this.Hub.UserCount.ToString(CultureInfo.InvariantCulture)),
            ("Share of all users", ByteSize.Format(this.Hub.TotalShare)),
            ("Text encoding", this.Hub.EncodingName),
            ("Your nick", this.Hub.OwnNick),
            ("Your role", role),
            ("Your address as the hub sees it", this.Hub.OwnIp ?? String.Empty),
        ]);
    }

    /// <summary>
    /// Method that copies the address of this hub to the clipboard.
    /// </summary>
    private async Task OnCopyAddressAsync()
    {
        await StorageService.CopyTextAsync(this.Hub.Address);
    }

    /// <summary>
    /// Method that opens a search for the TTH of a magnet link in a chat line.
    /// </summary>
    private void OnOpenMagnet(ChatLineViewModel? line)
    {
        if (line?.Magnet == null)
        {
            return;
        }
        this.Shell.OpenSearch(line.Magnet.Tth);
    }

    /// <summary>
    /// Method that switches the hub encoding, stores it in the favorite and reconnects, so the user list and topic are read again.
    /// </summary>
    private async Task ChangeEncodingAsync(EncodingOption option)
    {
        try
        {
            this.Hub.SetEncoding(option.Name);
            FavoriteHub? favorite = this.Shell.Client.Favorites.Find(this.Hub.Address);
            if (favorite != null)
            {
                favorite.Encoding = option.Name;
                this.Shell.Client.Favorites.AddOrUpdate(favorite);
            }
            this.EncodingText = this.Hub.EncodingName;
            await this.Hub.DisconnectAsync();
            await this.Hub.ConnectAsync();
        }
        catch (Exception exception)
        {
            AppLog.Error("Changing the encoding failed", exception);
            this.Shell.ShowNotice($"Changing the encoding failed: {exception.Message}", true);
        }
    }

    /// <summary>
    /// Method that queues a chat line for the UI thread.
    /// </summary>
    private void OnChatReceived(Object? sender, ChatMessage message)
    {
        UiDispatcher.Post(() => this.AddChatLine(message));
    }

    /// <summary>
    /// Method that hands a private message to the shell on the UI thread.
    /// </summary>
    private void OnPrivateReceived(Object? sender, PrivateMessageEventArgs args)
    {
        UiDispatcher.Post(() => this.Shell.ReceivePrivateMessage(this, args));
    }

    /// <summary>
    /// Method that collects a changed user for the next flush.
    /// </summary>
    private void OnUserUpdated(Object? sender, HubUser user)
    {
        lock (this._pendingSync)
        {
            this._pendingUpdates[user.Key] = user;
            this._pendingRemovals.Remove(user.Key);
        }
    }

    /// <summary>
    /// Method that collects a user that left for the next flush.
    /// </summary>
    private void OnUserLeft(Object? sender, HubUser user)
    {
        lock (this._pendingSync)
        {
            this._pendingUpdates.Remove(user.Key);
            this._pendingRemovals.Add(user.Key);
        }
    }

    /// <summary>
    /// Method that marks the whole user list for clearing at the next flush.
    /// </summary>
    private void OnUsersCleared(Object? sender, EventArgs args)
    {
        lock (this._pendingSync)
        {
            this._pendingUpdates.Clear();
            this._pendingRemovals.Clear();
            this._pendingClear = true;
        }
    }

    /// <summary>
    /// Method that updates the state text on the UI thread.
    /// </summary>
    private void OnStateChanged(Object? sender, EventArgs args)
    {
        UiDispatcher.Post(this.UpdateState);
    }

    /// <summary>
    /// Method that reads the commands of the hub again on the UI thread.
    /// </summary>
    private void OnUserCommandsChanged(Object? sender, EventArgs args)
    {
        UiDispatcher.Post(this.RebuildUserCommands);
    }

    /// <summary>
    /// Method that fills the two lists of hub commands: the ones for the menu of a user and the ones for the menu of the hub.
    /// </summary>
    private void RebuildUserCommands()
    {
        this.UserCommands.Clear();
        foreach (UserCommand command in this.Hub.GetUserCommands(UserCommandContext.User))
        {
            this.UserCommands.Add(new UserCommandViewModel(command, item => this.RunUserCommandAsync(item, true)));
        }
        this.HubCommands.Clear();
        foreach (UserCommand command in this.Hub.GetUserCommands(UserCommandContext.Hub))
        {
            this.HubCommands.Add(new UserCommandViewModel(command, item => this.RunUserCommandAsync(item, false)));
        }
        this.OnPropertyChanged(nameof(this.HasUserCommands));
        this.OnPropertyChanged(nameof(this.HasHubCommands));
    }

    /// <summary>
    /// Method that sends a hub command. A command of the user list is sent for the selected user.
    /// Each question of the command opens the input dialog, and cancelling one of them sends nothing.
    /// </summary>
    private async Task RunUserCommandAsync(UserCommand command, bool needsUser)
    {
        HubUser? user = needsUser ? this.SelectedPeer?.User : null;
        if (needsUser && user == null)
        {
            return;
        }
        Dictionary<String, String> answers = [];
        foreach (String question in UserCommandText.GetQuestions(command.Text))
        {
            String? answer = await this.Shell.InputDialog.AskAsync(command.Title, question);
            if (answer == null)
            {
                return;
            }
            answers[question] = answer;
        }
        await this.Hub.SendUserCommandAsync(command, user, answers);
    }

    /// <summary>
    /// Method that updates the name and topic on the UI thread.
    /// </summary>
    private void OnInfoChanged(Object? sender, EventArgs args)
    {
        UiDispatcher.Post(() =>
        {
            this.Title = this.Hub.Name;
            this.Topic = this.Hub.Topic;
            this.Subtitle = this.Hub.Address;
            this.EncodingText = this.Hub.EncodingName;
        });
    }

    /// <summary>
    /// Method that shows the password box.
    /// </summary>
    private void OnPasswordRequested(Object? sender, EventArgs args)
    {
        UiDispatcher.Post(() => this.IsPasswordRequested = true);
    }

    /// <summary>
    /// Method that applies the collected user changes to the peer list.
    /// </summary>
    private void OnFlushTimer(Object? sender, EventArgs args)
    {
        Dictionary<String, HubUser>? updates = null;
        List<String> removals = [];
        bool clear = false;
        lock (this._pendingSync)
        {
            bool hasChanges = this._pendingUpdates.Count > 0 || this._pendingRemovals.Count > 0 || this._pendingClear;
            if (hasChanges)
            {
                updates = new Dictionary<String, HubUser>(this._pendingUpdates);
                removals = [.. this._pendingRemovals];
                clear = this._pendingClear;
                this._pendingUpdates.Clear();
                this._pendingRemovals.Clear();
                this._pendingClear = false;
            }
        }
        this.UpdateUserListLoading(updates == null ? 0 : updates.Count + removals.Count);
        if (updates == null)
        {
            return;
        }
        if (clear)
        {
            this._peers.Clear();
            this._peerByKey.Clear();
        }
        bool announce = this.Shell.Client.Settings.ShowJoinsAndParts && DateTime.Now - this._connectedAt > TimeSpan.FromSeconds(10);
        foreach (String key in removals)
        {
            PeerViewModel? peer = null;
            bool found = this._peerByKey.Remove(key, out peer);
            if (!found || peer == null)
            {
                continue;
            }
            this._peers.Remove(peer);
            if (announce)
            {
                this.AddChatLine(new ChatMessage { Text = $"{peer.Nick} left.", Kind = ChatMessageKind.Status, StatusKind = ChatStatusKind.JoinPart, });
            }
        }
        foreach (HubUser user in updates.Values)
        {
            this.ApplyUser(user, announce);
        }
        this.UpdateCounts();
    }

    /// <summary>
    /// Method that ends the loading state of the user list once the hub has sent it. NMDC hubs do not mark the end of the user list,
    /// so the number of changes is used: right after the login the hub sends the users, many in each 250 ms interval of the timer, and
    /// afterwards only users who join, leave or change their data. The list counts as loaded at the first interval, at least
    /// 1 second after the login, with fewer than UserListQuietChanges changes, and 20 seconds after the login in any case.
    /// </summary>
    private void UpdateUserListLoading(Int32 changes)
    {
        if (!this.IsUserListLoading || this.Hub.State != HubState.Connected)
        {
            return;
        }
        TimeSpan sinceLogin = DateTime.Now - this._connectedAt;
        bool isQuiet = sinceLogin >= _userListMinimumTime && changes < UserListQuietChanges;
        if (isQuiet || sinceLogin >= _userListMaximumTime)
        {
            this.IsUserListLoading = false;
        }
    }

    /// <summary>
    /// Method that adds or updates one peer row.
    /// </summary>
    private void ApplyUser(HubUser user, bool announce)
    {
        PeerViewModel? existing = null;
        bool found = this._peerByKey.TryGetValue(user.Key, out existing);
        if (found && existing != null)
        {
            existing.Update(user);
            this.UpdatePeerAccess(existing);
            this.UpdatePeerTransfers(existing);
            return;
        }
        PeerViewModel peer = new(user);
        this.UpdatePeerAccess(peer);
        this.UpdatePeerTransfers(peer);
        this._peerByKey[user.Key] = peer;
        this._peers.Add(peer);
        if (announce && !user.IsSelf)
        {
            this.AddChatLine(new ChatMessage { Text = $"{user.Nick} joined.", Kind = ChatMessageKind.Status, StatusKind = ChatStatusKind.JoinPart, });
        }
    }

    /// <summary>
    /// Method that adds a chat line, trims old lines and counts unread messages.
    /// </summary>
    private void AddChatLine(ChatMessage message)
    {
        bool visible = this.IsShownInChat(message);
        if (!visible)
        {
            return;
        }
        String ownNick = this.Hub.OwnNick;
        bool isMention = !message.IsSelf && message.Kind != ChatMessageKind.Status && message.Text.Contains(ownNick, StringComparison.OrdinalIgnoreCase);
        ChatLineViewModel line = new(message, isMention);
        this.Messages.Add(line);
        while (this.Messages.Count > MaxChatLines)
        {
            this.Messages.RemoveAt(0);
        }
        if (message.Kind != ChatMessageKind.Status)
        {
            this.MarkUnread(isMention);
        }
    }

    /// <summary>
    /// Method that checks the chat settings for a status line. User messages are always shown.
    /// Hidden status lines are still in the log window.
    /// </summary>
    private bool IsShownInChat(ChatMessage message)
    {
        AppSettings settings = this.Shell.Client.Settings;
        return message.StatusKind switch
        {
            ChatStatusKind.Connection => settings.ChatShowConnectionStatus,
            ChatStatusKind.HubMessage => settings.ChatShowHubMessages,
            ChatStatusKind.Encoding => settings.ChatShowEncodingNotices,
            ChatStatusKind.JoinPart => settings.ShowJoinsAndParts,
            _ => true,
        };
    }

    /// <summary>
    /// Method that refreshes the user count and total share in the header.
    /// </summary>
    private void UpdateCounts()
    {
        Int64 total = this._peers.Sum(peer => peer.ShareSize);
        this.PeerSummary = $"{this._peers.Count} users, {ByteSize.Format(total)}";
        this.OnPropertyChanged(nameof(this.IsWaitingForUsers));
    }

    /// <summary>
    /// Method that copies the hub state into the header and the sidebar dot.
    /// </summary>
    private void UpdateState()
    {
        HubState state = this.Hub.State;
        this.IsConnected = state == HubState.Connected;
        this.StateText = state switch
        {
            HubState.Connected => "Connected",
            HubState.Connecting => "Connecting",
            HubState.Handshake => "Logging in",
            HubState.WaitingForPassword => "Password needed",
            _ => "Disconnected",
        };
        this.Status = state switch
        {
            HubState.Connected => PageStatus.Online,
            HubState.Disconnected => PageStatus.Offline,
            _ => PageStatus.Connecting,
        };
        // The user list loads from the start of a connection until the hub has sent the users, which UpdateUserListLoading detects.
        // While the hub waits for a password nothing arrives, and a disconnected hub sends nothing.
        bool isStarting = state == HubState.Connecting || state == HubState.Handshake;
        if (isStarting)
        {
            this.IsUserListLoading = true;
        }
        else if (state != HubState.Connected)
        {
            this.IsUserListLoading = false;
        }
        if (state == HubState.Connected)
        {
            this._connectedAt = DateTime.Now;
            this.IsPasswordRequested = false;
            this.IsUserListLoading = true;
        }
        this.Title = this.Hub.Name;
        this.Subtitle = this.Hub.Address;
    }

    /// <summary>
    /// Method that checks whether a peer matches the filter text.
    /// </summary>
    private bool FilterPeer(Object item)
    {
        if (item is not PeerViewModel peer)
        {
            return false;
        }
        String filter = this._peerFilter.Trim();
        if (filter.Length == 0)
        {
            return true;
        }
        bool inNick = peer.Nick.Contains(filter, StringComparison.OrdinalIgnoreCase);
        if (inNick)
        {
            return true;
        }
        bool inDescription = peer.Description.Contains(filter, StringComparison.OrdinalIgnoreCase);
        if (inDescription)
        {
            return true;
        }
        return peer.Client.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Command to send the input line.
    /// </summary>
    public AsyncRelayCommand OnSendCommand { get; }

    /// <summary>
    /// Command to reconnect.
    /// </summary>
    public AsyncRelayCommand OnReconnectCommand { get; }

    /// <summary>
    /// Command to disconnect.
    /// </summary>
    public AsyncRelayCommand OnDisconnectCommand { get; }

    /// <summary>
    /// Command to add the hub to the favorites.
    /// </summary>
    public RelayCommand OnAddFavoriteCommand { get; }

    /// <summary>
    /// Command to send the typed password.
    /// </summary>
    public AsyncRelayCommand OnSubmitPasswordCommand { get; }

    /// <summary>
    /// Command to open a private chat with the selected peer.
    /// </summary>
    public RelayCommand OnOpenPrivateCommand { get; }

    /// <summary>
    /// Command to browse the files of the selected peer.
    /// </summary>
    public RelayCommand OnBrowseFilesCommand { get; }

    /// <summary>
    /// Commands the hub defined for the menu of a user in the user list.
    /// </summary>
    public ObservableCollection<UserCommandViewModel> UserCommands { get; } = [];

    /// <summary>
    /// Commands the hub defined for the menu of the hub.
    /// </summary>
    public ObservableCollection<UserCommandViewModel> HubCommands { get; } = [];

    /// <summary>
    /// Whether the hub defined commands for the menu of a user.
    /// </summary>
    public bool HasUserCommands => this.UserCommands.Count > 0;

    /// <summary>
    /// Whether the hub defined commands for the menu of the hub.
    /// </summary>
    public bool HasHubCommands => this.HubCommands.Count > 0;

    /// <summary>
    /// Command to copy the nick of the selected peer.
    /// </summary>
    public AsyncRelayCommand OnCopyNickCommand { get; }

    /// <summary>
    /// Command to show the details of the selected user.
    /// </summary>
    public RelayCommand OnViewUserInfoCommand { get; }

    /// <summary>
    /// Command to show the details of this hub.
    /// </summary>
    public RelayCommand OnViewHubInfoCommand { get; }

    /// <summary>
    /// Command to copy the address of this hub.
    /// </summary>
    public AsyncRelayCommand OnCopyAddressCommand { get; }

    /// <summary>
    /// Command to put the selected peer on the allowed list.
    /// </summary>
    public RelayCommand OnAllowPeerCommand { get; }

    /// <summary>
    /// Command to remove the selected peer from the allowed list.
    /// </summary>
    public RelayCommand OnRemoveAllowedPeerCommand { get; }

    /// <summary>
    /// Command to block the selected peer.
    /// </summary>
    public RelayCommand OnBlockPeerCommand { get; }

    /// <summary>
    /// Command to unblock the selected peer.
    /// </summary>
    public RelayCommand OnUnblockPeerCommand { get; }

    /// <summary>
    /// Command to search for the file of a magnet link. The parameter is the chat line.
    /// </summary>
    public RelayCommand<ChatLineViewModel> OnOpenMagnetCommand { get; }

    /// <summary>
    /// The hub.
    /// </summary>
    public IHub Hub { get; }

    /// <summary>
    /// Chat lines.
    /// </summary>
    public ObservableCollection<ChatLineViewModel> Messages { get; } = [];

    /// <summary>
    /// Filtered and sorted peer rows.
    /// </summary>
    public DataGridCollectionView PeersView { get; }

    /// <summary>
    /// Selected peer.
    /// </summary>
    public PeerViewModel? SelectedPeer
    {
        get => this._selectedPeer;
        set
        {
            bool changed = this.SetProperty(ref this._selectedPeer, value);
            if (!changed)
            {
                return;
            }
            this.OnPropertyChanged(nameof(this.IsSelectedPeerBlocked));
            this.OnPropertyChanged(nameof(this.IsSelectedPeerAllowed));
        }
    }

    /// <summary>
    /// Whether the selected peer is blocked.
    /// </summary>
    public bool IsSelectedPeerBlocked
    {
        get
        {
            HubUser? user = this._selectedPeer?.User;
            AccessEntry? entry = user == null ? null : this.Shell.Client.Access.FindBlocked(this.Hub.Address, user.Nick, user.Cid, user.Ip);
            return entry != null;
        }
    }

    /// <summary>
    /// Whether the selected peer is on the allowed list.
    /// </summary>
    public bool IsSelectedPeerAllowed
    {
        get
        {
            HubUser? user = this._selectedPeer?.User;
            AccessEntry? entry = user == null ? null : this.Shell.Client.Access.FindAllowed(this.Hub.Address, user.Nick, user.Cid);
            return entry != null;
        }
    }

    /// <summary>
    /// Text in the peer filter box.
    /// </summary>
    public String PeerFilter
    {
        get => this._peerFilter;
        set
        {
            bool changed = this.SetProperty(ref this._peerFilter, value ?? String.Empty);
            if (changed)
            {
                this.PeersView.Refresh();
            }
        }
    }

    /// <summary>
    /// Text in the chat input box.
    /// </summary>
    public String InputText
    {
        get => this._inputText;
        set => this.SetProperty(ref this._inputText, value ?? String.Empty);
    }

    /// <summary>
    /// Text in the password box.
    /// </summary>
    public String PasswordText
    {
        get => this._passwordText;
        set => this.SetProperty(ref this._passwordText, value ?? String.Empty);
    }

    /// <summary>
    /// Whether the password box is shown.
    /// </summary>
    public bool IsPasswordRequested
    {
        get => this._isPasswordRequested;
        set => this.SetProperty(ref this._isPasswordRequested, value);
    }

    /// <summary>
    /// Hub topic.
    /// </summary>
    public String Topic
    {
        get => this._topic;
        set => this.SetProperty(ref this._topic, value);
    }

    /// <summary>
    /// Connection state for display.
    /// </summary>
    public String StateText
    {
        get => this._stateText;
        set => this.SetProperty(ref this._stateText, value);
    }

    /// <summary>
    /// Whether the login finished.
    /// </summary>
    public bool IsConnected
    {
        get => this._isConnected;
        set => this.SetProperty(ref this._isConnected, value);
    }

    /// <summary>
    /// Whether the user list is on the left of the chat.
    /// </summary>
    public bool UsersOnLeft => this.Shell.Client.Settings.HubUsersOnLeft;

    /// <summary>
    /// Encodings for the selector in the header.
    /// </summary>
    public IReadOnlyList<EncodingOption> EncodingOptions => EncodingOption.All;

    /// <summary>
    /// Whether the hub encoding can be changed, which is true for NMDC hubs.
    /// </summary>
    public bool CanChangeEncoding => this.Hub.CanChangeEncoding;

    /// <summary>
    /// Encoding chosen in the header. A change switches the encoding and reconnects.
    /// </summary>
    public EncodingOption SelectedEncoding
    {
        get => this._selectedEncoding;
        set
        {
            EncodingOption option = value ?? EncodingOption.All[0];
            bool changed = this.SetProperty(ref this._selectedEncoding, option);
            if (changed)
            {
                _ = this.ChangeEncodingAsync(option);
            }
        }
    }

    /// <summary>
    /// Encoding in use, for example "Auto: windows-1251".
    /// </summary>
    public String EncodingText
    {
        get => this._encodingText;
        set => this.SetProperty(ref this._encodingText, value);
    }

    /// <summary>
    /// User count and total share.
    /// </summary>
    public String PeerSummary
    {
        get => this._peerSummary;
        set => this.SetProperty(ref this._peerSummary, value);
    }

    /// <summary>
    /// Whether the user list is still arriving: from the start of a connection until the hub has sent the users after the login.
    /// The header of the user list shows the loading animation meanwhile.
    /// </summary>
    public bool IsUserListLoading
    {
        get => this._isUserListLoading;
        private set
        {
            bool changed = this.SetProperty(ref this._isUserListLoading, value);
            if (changed)
            {
                this.OnPropertyChanged(nameof(this.IsWaitingForUsers));
            }
        }
    }

    /// <summary>
    /// Whether the user list is loading and has no users yet. The middle of the list then shows the loading animation with a text.
    /// </summary>
    public bool IsWaitingForUsers => this._isUserListLoading && this._peers.Count == 0;

    /// <summary>
    /// Fewer changes than this in one 250 ms interval of the timer mean that the hub has finished sending the user list.
    /// </summary>
    private const Int32 UserListQuietChanges = 10;

    /// <summary>
    /// Time after the login before the user list can count as loaded, since the first users may arrive a moment after the login.
    /// </summary>
    private static readonly TimeSpan _userListMinimumTime = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Time after the login after which the user list counts as loaded in any case, also on a hub where users change all the time.
    /// </summary>
    private static readonly TimeSpan _userListMaximumTime = TimeSpan.FromSeconds(20);

    private readonly ObservableCollection<PeerViewModel> _peers = [];
    private readonly Dictionary<String, PeerViewModel> _peerByKey = new(StringComparer.Ordinal);
    private readonly Lock _pendingSync = new();
    private readonly Dictionary<String, HubUser> _pendingUpdates = new(StringComparer.Ordinal);
    private readonly HashSet<String> _pendingRemovals = new(StringComparer.Ordinal);
    private readonly DispatcherTimer _flushTimer;
    private bool _pendingClear;
    private DateTime _connectedAt = DateTime.MaxValue;
    private PeerViewModel? _selectedPeer;
    private readonly HashSet<String> _uploadKeys = new(StringComparer.Ordinal);
    private readonly HashSet<String> _downloadKeys = new(StringComparer.Ordinal);
    private String _peerFilter = String.Empty;
    private String _inputText = String.Empty;
    private String _passwordText = String.Empty;
    private bool _isPasswordRequested;
    private String _topic = String.Empty;
    private String _stateText = String.Empty;
    private bool _isConnected;
    private bool _isUserListLoading;
    private String _peerSummary = "0 users";
    private EncodingOption _selectedEncoding;
    private String _encodingText;
}
