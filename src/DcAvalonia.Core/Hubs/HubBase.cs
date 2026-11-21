using System.Net;
using System.Text;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Net;
using DcAvalonia.Core.Search;
using DcAvalonia.Core.Share;

namespace DcAvalonia.Core.Hubs;

/// <summary>
/// Class that holds the connection loop, reconnect logic, user list and events that the NMDC and ADC hubs share.
/// </summary>
public abstract class HubBase : IHub
{
    /// <summary>
    /// Constructor that stores the login options and the parsed address.
    /// </summary>
    protected HubBase(HubConnectOptions options, HubAddress address, IClientContext client)
    {
        this.Options = options;
        this.Client = client;
        this._address = address;
        this.Name = address.ToString();
        String nick = String.IsNullOrWhiteSpace(options.Nick) ? client.Nick : options.Nick;
        this.OwnNick = SanitizeNick(nick);
    }

    /// <summary>
    /// Method that starts the connection loop on a background task. It returns at once.
    /// </summary>
    public Task ConnectAsync()
    {
        lock (this._runSync)
        {
            if (this._runTask != null && !this._runTask.IsCompleted)
            {
                return Task.CompletedTask;
            }
            this._cancellation = new CancellationTokenSource();
            CancellationToken token = this._cancellation.Token;
            this._runTask = Task.Run(() => this.RunLoopAsync(token));
        }
        return Task.CompletedTask;
    }

    /// <summary>
    /// Method that closes the connection and stops reconnecting.
    /// </summary>
    public async Task DisconnectAsync()
    {
        Task? runTask;
        lock (this._runSync)
        {
            this._cancellation?.Cancel();
            runTask = this._runTask;
        }
        LineConnection? connection = this._connection;
        if (connection != null)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }
        if (runTask == null)
        {
            return;
        }
        try
        {
            await runTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            AppLog.Warn($"Hub {this.Address} did not stop within 5 seconds");
        }
    }

    /// <summary>
    /// Method that returns a snapshot of the user list.
    /// </summary>
    public IReadOnlyList<HubUser> GetUsers()
    {
        lock (this.UsersLock)
        {
            return [.. this.Users.Values];
        }
    }

    /// <summary>
    /// Method that finds an online user by nick.
    /// </summary>
    public HubUser? FindUserByNick(String nick)
    {
        lock (this.UsersLock)
        {
            return this.Users.Values.FirstOrDefault(user => user.Nick == nick);
        }
    }

    /// <summary>
    /// Method that finds an online user by CID.
    /// </summary>
    public HubUser? FindUserByCid(String cid)
    {
        if (cid.Length == 0)
        {
            return null;
        }
        lock (this.UsersLock)
        {
            return this.Users.Values.FirstOrDefault(user => user.Cid == cid);
        }
    }

    /// <summary>
    /// Local time of the login to the hub, or null while the hub is not connected.
    /// </summary>
    public DateTime? LoggedInAt { get; private set; }

    /// <summary>
    /// Method that stores the IP address of an online user that was seen on a direct connection or in a direct search reply,
    /// and raises UserUpdated when the address is new. A user who is not in the user list is left out.
    /// </summary>
    public void SetUserAddress(HubUser user, IPAddress address)
    {
        IPAddress plain = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        String text = plain.ToString();
        bool isIpv6 = plain.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6;
        String known = isIpv6 ? user.Ip6 : user.Ip;
        if (user.IsSelf || known == text)
        {
            return;
        }
        HubUser? listed = this.GetUser(user.Key);
        if (!ReferenceEquals(listed, user))
        {
            return;
        }
        if (isIpv6)
        {
            user.Ip6 = text;
        }
        else
        {
            user.Ip = text;
        }
        this.UpdateUser(user);
    }

    /// <summary>
    /// Method that makes the lines that follow be read from one zlib stream, after the hub announced it with $ZOn or ZON.
    /// </summary>
    protected void StartCompressedInput()
    {
        this._connection?.StartCompressedInput();
    }

    /// <summary>
    /// Method that sends a line to the main chat.
    /// </summary>
    public abstract Task SendChatAsync(String text);

    /// <summary>
    /// Method that sends a private message to a user.
    /// </summary>
    public abstract Task SendPrivateAsync(HubUser user, String text);

    /// <summary>
    /// Method that sends the password after the hub asked for it.
    /// </summary>
    public abstract Task SubmitPasswordAsync(String password);

    /// <summary>
    /// Method that sends a search to the hub.
    /// </summary>
    public abstract Task SendSearchAsync(SearchQuery query);

    /// <summary>
    /// Method that answers an incoming search.
    /// </summary>
    public abstract Task SendSearchResultsAsync(IncomingSearch search, IReadOnlyList<ShareMatch> matches);

    /// <summary>
    /// Method that tells a user which blocks of a file this client has (partial file sharing).
    /// </summary>
    public abstract Task SendPartialResultAsync(HubUser? user, String replyHost, Int32 replyPort, String tth, IReadOnlyList<(Int32 Start, Int32 End)> blocks, bool wantsReply);

    /// <summary>
    /// Method that asks a user to open a peer connection.
    /// </summary>
    public abstract Task RequestPeerConnectionAsync(HubUser user, String token);

    /// <summary>
    /// Method that sends the identity to the hub again.
    /// </summary>
    public abstract Task SendIdentityAsync();

    /// <summary>
    /// Method that sends a command the hub defined. user is the selected user for commands of the user list,
    /// and answers holds the typed line for each question the command asks.
    /// </summary>
    public abstract Task SendUserCommandAsync(UserCommand command, HubUser? user, IReadOnlyDictionary<String, String> answers);

    /// <summary>
    /// Method that returns the commands the hub defined for a place in the window, in the order the hub sent them.
    /// </summary>
    public IReadOnlyList<UserCommand> GetUserCommands(UserCommandContext context)
    {
        lock (this._userCommandsLock)
        {
            return [.. this._userCommands.Where(command => (command.Contexts & context) != 0)];
        }
    }

    /// <summary>
    /// Method that stores a command the hub defined and raises UserCommandsChanged. A command with the same title is replaced.
    /// </summary>
    protected void AddUserCommand(UserCommand command)
    {
        lock (this._userCommandsLock)
        {
            this._userCommands.RemoveAll(other => other.Title == command.Title);
            this._userCommands.Add(command);
        }
        this.UserCommandsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that removes commands from the given places and raises UserCommandsChanged. With a title only that command is changed.
    /// A command that is left without a place is deleted.
    /// </summary>
    protected void RemoveUserCommands(UserCommandContext contexts, String? title)
    {
        lock (this._userCommandsLock)
        {
            foreach (UserCommand command in this._userCommands)
            {
                bool isMeant = title == null || command.Title == title;
                if (isMeant)
                {
                    command.Contexts &= ~contexts;
                }
            }
            this._userCommands.RemoveAll(command => command.Contexts == UserCommandContext.None);
        }
        this.UserCommandsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that returns the value for a placeholder of a hub command: the own nick, the nick of the selected user,
    /// or the typed answer for "line:question". An unknown name gives an empty text.
    /// </summary>
    protected virtual String GetUserCommandValue(String name, HubUser? user, IReadOnlyDictionary<String, String> answers)
    {
        bool isQuestion = name.StartsWith(UserCommandText.LinePrefix, StringComparison.Ordinal);
        if (isQuestion)
        {
            String? answer = null;
            answers.TryGetValue(name.Substring(UserCommandText.LinePrefix.Length), out answer);
            return answer ?? String.Empty;
        }
        return name switch
        {
            "mynick" or "myNI" => this.OwnNick,
            "nick" or "userNI" => user?.Nick ?? String.Empty,
            _ => String.Empty,
        };
    }

    /// <summary>
    /// Method that switches the text encoding. Only NMDC hubs support it, ADC is always UTF-8.
    /// </summary>
    public virtual void SetEncoding(String name)
    {
    }

    /// <summary>
    /// Method that sends the first protocol line after the connection opened.
    /// </summary>
    protected abstract Task OnConnectedAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Method that handles one line from the hub, without the separator.
    /// </summary>
    protected abstract Task HandleLineAsync(Byte[] line, CancellationToken cancellationToken);

    /// <summary>
    /// Method that clears protocol state before a new connection attempt.
    /// </summary>
    protected virtual void ResetSession()
    {
        this.IsOperator = false;
        this.IsRegistered = false;
        this.OwnIp = null;
    }

    /// <summary>
    /// Method that sends one protocol line. The separator is added here.
    /// </summary>
    protected async Task SendLineAsync(String text)
    {
        LineConnection? connection = this._connection;
        if (connection == null)
        {
            return;
        }
        Char separator = (Char)connection.Separator;
        this.LogTraffic(">>", text);
        try
        {
            await connection.SendTextAsync($"{text}{separator}", this.Encoding, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or System.Net.Sockets.SocketException)
        {
            AppLog.Warn($"Send to {this.Address} failed: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that sends raw bytes to the hub.
    /// </summary>
    protected async Task SendRawAsync(Byte[] data)
    {
        LineConnection? connection = this._connection;
        if (connection == null)
        {
            return;
        }
        try
        {
            await connection.SendAsync(data, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or System.Net.Sockets.SocketException)
        {
            AppLog.Warn($"Send to {this.Address} failed: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that changes the state and raises StateChanged.
    /// </summary>
    protected void SetState(HubState state)
    {
        if (this.State == state)
        {
            return;
        }
        this.State = state;
        if (state == HubState.Connected)
        {
            this.LoggedInAt = DateTime.Now;
        }
        else
        {
            // The reconnect pause and the redirect count start again only after a session that stayed logged in for a while. A hub that
            // logs the client in and disconnects or redirects it at once, as hubs do with a too small share, gets longer pauses.
            if (this.LoggedInAt != null && DateTime.Now - this.LoggedInAt.Value >= _stableSessionTime)
            {
                this._reconnectAttempt = 0;
                this._redirectsInRow = 0;
            }
            this.LoggedInAt = null;
        }
        this.StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that sets the hub name and raises InfoChanged.
    /// </summary>
    protected void SetHubName(String name)
    {
        this.Name = name;
        this.InfoChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that sets the hub topic and raises InfoChanged.
    /// </summary>
    protected void SetTopic(String topic)
    {
        this.Topic = topic;
        this.InfoChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that raises InfoChanged, used when the encoding display changes.
    /// </summary>
    protected void RaiseInfoChanged()
    {
        this.InfoChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that adds a status line to the chat and writes it to the log. The UI decides from the kind whether the chat shows it.
    /// </summary>
    protected void AddStatus(String text, ChatStatusKind kind)
    {
        AppLog.Info($"{this.Name}: {text}", LogCategory.Hub);
        ChatMessage message = new()
        {
            Text = text,
            Kind = ChatMessageKind.Status,
            StatusKind = kind,
        };
        this.ChatReceived?.Invoke(this, message);
    }

    /// <summary>
    /// Method that raises ChatReceived for a chat line and writes it to the log when chat logging is on.
    /// </summary>
    protected void RaiseChat(ChatMessage message)
    {
        bool logChat = AppLog.IsEnabled(LogLevel.Info, LogCategory.Chat);
        if (logChat)
        {
            AppLog.Info($"{this.Name} <{message.Nick}> {message.Text}", LogCategory.Chat);
        }
        this.ChatReceived?.Invoke(this, message);
    }

    /// <summary>
    /// Method that raises PrivateReceived and writes the message to the log when chat logging is on.
    /// </summary>
    protected void RaisePrivate(HubUser otherUser, ChatMessage message)
    {
        this.RaisePrivate(otherUser, message, false);
    }

    /// <summary>
    /// Method that raises PrivateReceived for a message that came over a direct encrypted connection with the other client.
    /// </summary>
    internal void ReceiveDirectPrivate(HubUser otherUser, ChatMessage message)
    {
        this.RaisePrivate(otherUser, message, true);
    }

    /// <summary>
    /// Method that raises PrivateReceived with the way the message came, and writes it to the log when chat logging is on.
    /// </summary>
    private void RaisePrivate(HubUser otherUser, ChatMessage message, bool isDirect)
    {
        bool logChat = AppLog.IsEnabled(LogLevel.Info, LogCategory.Chat);
        if (logChat)
        {
            String way = isDirect ? " (direct)" : String.Empty;
            AppLog.Info($"{this.Name} private from {otherUser.Nick}{way}: {message.Text}", LogCategory.Chat);
        }
        this.PrivateReceived?.Invoke(this, new PrivateMessageEventArgs(otherUser, message, isDirect));
    }

    /// <summary>
    /// Method that writes a protocol line to the log when protocol logging is on. Passwords are masked.
    /// </summary>
    protected void LogTraffic(String direction, String line)
    {
        bool enabled = AppLog.IsEnabled(LogLevel.Debug, LogCategory.Protocol);
        if (!enabled)
        {
            return;
        }
        bool isPassword = line.StartsWith("$MyPass ", StringComparison.Ordinal) || line.StartsWith("HPAS ", StringComparison.Ordinal);
        String safeLine = isPassword ? $"{line.Substring(0, line.IndexOf(' '))} ***" : line;
        AppLog.Debug($"{this.Address} {direction} {safeLine}", LogCategory.Protocol);
    }

    /// <summary>
    /// Method that raises PasswordRequested and sets the waiting state.
    /// </summary>
    protected void RaisePasswordRequested()
    {
        this.SetState(HubState.WaitingForPassword);
        this.AddStatus("The hub asks for a password.", ChatStatusKind.Connection);
        this.PasswordRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that raises SearchRequested.
    /// </summary>
    protected void RaiseSearchRequested(IncomingSearch search)
    {
        this.SearchRequested?.Invoke(this, search);
    }

    /// <summary>
    /// Method that raises PartialResultReceived.
    /// </summary>
    protected void RaisePartialResult(PartialSearchResult result)
    {
        this.PartialResultReceived?.Invoke(this, result);
    }

    /// <summary>
    /// Method that raises SearchResultReceived.
    /// </summary>
    protected void RaiseSearchResult(SearchResult result)
    {
        this.SearchResultReceived?.Invoke(this, result);
    }

    /// <summary>
    /// Method that raises PeerConnectionRequested.
    /// </summary>
    protected void RaisePeerConnectionRequested(PeerConnectionRequest request)
    {
        this.PeerConnectionRequested?.Invoke(this, request);
    }

    /// <summary>
    /// Method that stores a user and raises UserUpdated.
    /// </summary>
    protected void UpdateUser(HubUser user)
    {
        lock (this.UsersLock)
        {
            this.Users[user.Key] = user;
        }
        this.UserUpdated?.Invoke(this, user);
    }

    /// <summary>
    /// Method that removes a user by key and raises UserLeft.
    /// </summary>
    protected void RemoveUser(String key)
    {
        HubUser? user = null;
        lock (this.UsersLock)
        {
            bool removed = this.Users.Remove(key, out user);
            if (!removed)
            {
                return;
            }
        }
        if (user != null)
        {
            this.UserLeft?.Invoke(this, user);
        }
    }

    /// <summary>
    /// Method that returns the user with a key, or null.
    /// </summary>
    protected HubUser? GetUser(String key)
    {
        HubUser? user = null;
        lock (this.UsersLock)
        {
            this.Users.TryGetValue(key, out user);
        }
        return user;
    }

    /// <summary>
    /// Method that switches the hub to a new address and reconnects there at once.
    /// </summary>
    protected async Task RedirectAsync(String target)
    {
        HubAddress? address = HubAddress.Parse(target);
        if (address == null)
        {
            this.AddStatus($"The hub sent an invalid redirect address: {target}", ChatStatusKind.HubMessage);
            return;
        }
        this.AddStatus($"Redirected to {address}", ChatStatusKind.Connection);
        bool isSameHub = String.Equals(address.Host, this._address.Host, StringComparison.OrdinalIgnoreCase) && address.Port == this._address.Port;
        this._redirectsInRow++;
        // A redirect is followed at once, except a redirect to the same hub or a redirect after several others without a stable session.
        // Hubs send both after a rejection, for example for a too small share, or redirect between two of their addresses, which would
        // reconnect the client every second without end. These redirects wait for the usual reconnect pause instead.
        this._redirectWaits = isSameHub || this._redirectsInRow > MaxRedirectsInRow;
        if (isSameHub)
        {
            this.AddStatus("The hub sent the client back to the same address. The client connects again after a pause.", ChatStatusKind.Connection);
        }
        else if (this._redirectWaits)
        {
            this.AddStatus($"The hub redirected the client {this._redirectsInRow} times in a row. The client follows after a pause.", ChatStatusKind.Connection);
        }
        this._address = address;
        this._redirectPending = true;
        this.InfoChanged?.Invoke(this, EventArgs.Empty);
        LineConnection? connection = this._connection;
        if (connection != null)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that stops reconnecting after the current connection ends, used after a fatal hub error.
    /// </summary>
    protected void StopReconnecting()
    {
        this._stopReconnect = true;
    }

    /// <summary>
    /// Method that connects, reads lines and reconnects with a growing delay until the hub is closed.
    /// </summary>
    private async Task RunLoopAsync(CancellationToken token)
    {
        this._stopReconnect = false;
        this._reconnectAttempt = 0;
        this._redirectsInRow = 0;
        while (!token.IsCancellationRequested)
        {
            this._redirectPending = false;
            this._redirectWaits = false;
            await this.RunOnceAsync(token).ConfigureAwait(false);
            if (token.IsCancellationRequested)
            {
                break;
            }
            if (this._redirectPending && !this._redirectWaits)
            {
                continue;
            }
            if (!this.Options.AutoReconnect || this._stopReconnect)
            {
                break;
            }
            this._reconnectAttempt++;
            Int32 seconds = Math.Min(60, 10 * this._reconnectAttempt);
            this.AddStatus($"Reconnecting in {seconds} seconds.", ChatStatusKind.Connection);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(seconds), token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>
    /// Method that runs one connection from connect to disconnect.
    /// </summary>
    private async Task RunOnceAsync(CancellationToken token)
    {
        HubAddress address = this._address;
        using CancellationTokenSource keepAliveStop = new();
        try
        {
            this.ResetSession();
            this.SetState(HubState.Connecting);
            this.AddStatus($"Connecting to {address}", ChatStatusKind.Connection);
            Byte separator = address.IsAdc ? (Byte)'\n' : (Byte)'|';
            this._connection = await LineConnection.ConnectAsync(address.Host, address.Port, address.UseTls, address.Keyprint, separator, token).ConfigureAwait(false);
            this.SetState(HubState.Handshake);
            this.AddStatus("Connected, logging in.", ChatStatusKind.Connection);
            await this.OnConnectedAsync(token).ConfigureAwait(false);
            _ = this.KeepAliveLoopAsync(keepAliveStop.Token);
            while (!token.IsCancellationRequested)
            {
                Byte[]? line = await this._connection.ReadLineAsync(token).ConfigureAwait(false);
                if (line == null)
                {
                    break;
                }
                if (line.Length == 0)
                {
                    continue;
                }
                await this.HandleLineAsync(line, token).ConfigureAwait(false);
            }
            this.AddStatus("Disconnected.", ChatStatusKind.Connection);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            this.AddStatus("Disconnected.", ChatStatusKind.Connection);
        }
        catch (Exception exception) when (this._redirectPending)
        {
            AppLog.Info($"Connection to {address} closed for a redirect: {exception.Message}");
        }
        catch (Exception exception)
        {
            AppLog.Warn($"Hub {address} connection error: {exception.Message}");
            this.AddStatus($"Connection error: {exception.Message}", ChatStatusKind.Connection);
        }
        finally
        {
            keepAliveStop.Cancel();
            LineConnection? connection = this._connection;
            this._connection = null;
            if (connection != null)
            {
                await connection.DisposeAsync().ConfigureAwait(false);
            }
            lock (this.UsersLock)
            {
                this.Users.Clear();
            }
            this.UsersCleared?.Invoke(this, EventArgs.Empty);
            this.RemoveUserCommands(UserCommandContext.All, null);
            this.SetState(HubState.Disconnected);
        }
    }

    /// <summary>
    /// Method that sends an empty line every two minutes, so idle connections are not dropped by routers.
    /// </summary>
    private async Task KeepAliveLoopAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(_keepAliveInterval, token).ConfigureAwait(false);
                LineConnection? connection = this._connection;
                if (connection == null)
                {
                    return;
                }
                await connection.SendAsync(new[] { connection.Separator }, token).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The keep-alive ends together with the connection.
        }
    }

    /// <summary>
    /// Method that replaces characters NMDC does not allow in a nick.
    /// </summary>
    private static String SanitizeNick(String nick)
    {
        String trimmed = nick.Trim();
        if (trimmed.Length == 0)
        {
            return $"user{Random.Shared.Next(1000, 9999)}";
        }
        return trimmed
            .Replace(' ', '_')
            .Replace('$', '_')
            .Replace('|', '_')
            .Replace('<', '_')
            .Replace('>', '_');
    }

    /// <summary>
    /// Event raised when State changes.
    /// </summary>
    public event EventHandler? StateChanged;

    /// <summary>
    /// Event raised when the hub name, topic or address changes.
    /// </summary>
    public event EventHandler? InfoChanged;

    /// <summary>
    /// Event raised when a user joins or their data changes.
    /// </summary>
    public event EventHandler<HubUser>? UserUpdated;

    /// <summary>
    /// Event raised when a user leaves.
    /// </summary>
    public event EventHandler<HubUser>? UserLeft;

    /// <summary>
    /// Event raised when the user list is cleared after a disconnect.
    /// </summary>
    public event EventHandler? UsersCleared;

    /// <summary>
    /// Event raised for each main chat line and status line.
    /// </summary>
    public event EventHandler<ChatMessage>? ChatReceived;

    /// <summary>
    /// Event raised for each private message.
    /// </summary>
    public event EventHandler<PrivateMessageEventArgs>? PrivateReceived;

    /// <summary>
    /// Event raised when the hub asks for a password and none is stored.
    /// </summary>
    public event EventHandler? PasswordRequested;

    /// <summary>
    /// Event raised for each search from another user.
    /// </summary>
    public event EventHandler<IncomingSearch>? SearchRequested;

    /// <summary>
    /// Event raised for each search result that arrives through the hub.
    /// </summary>
    public event EventHandler<SearchResult>? SearchResultReceived;

    /// <summary>
    /// Event raised when another user tells through the hub which blocks of a file it has.
    /// </summary>
    public event EventHandler<PartialSearchResult>? PartialResultReceived;

    /// <summary>
    /// Event raised when another user asks for a peer connection.
    /// </summary>
    public event EventHandler<PeerConnectionRequest>? PeerConnectionRequested;

    /// <summary>
    /// Event raised when the hub added or removed commands.
    /// </summary>
    public event EventHandler? UserCommandsChanged;

    /// <summary>
    /// Normal form of the hub address.
    /// </summary>
    public String Address => this._address.ToString();

    /// <summary>
    /// Parsed hub address.
    /// </summary>
    public HubAddress ParsedAddress => this._address;

    /// <summary>
    /// Hub name, or the address until the hub sends its name.
    /// </summary>
    public String Name { get; private set; }

    /// <summary>
    /// Hub topic or description.
    /// </summary>
    public String Topic { get; private set; } = String.Empty;

    /// <summary>
    /// Connection state.
    /// </summary>
    public HubState State { get; private set; } = HubState.Disconnected;

    /// <summary>
    /// Whether the hub speaks ADC.
    /// </summary>
    public bool IsAdc => this._address.IsAdc;

    /// <summary>
    /// Nick of the local user on this hub.
    /// </summary>
    public String OwnNick { get; protected set; }

    /// <summary>
    /// Whether the local user has operator rights.
    /// </summary>
    public bool IsOperator { get; protected set; }

    /// <summary>
    /// Whether the local user logged in with a password.
    /// </summary>
    public bool IsRegistered { get; protected set; }

    /// <summary>
    /// Text encoding of the hub.
    /// </summary>
    public abstract Encoding Encoding { get; }

    /// <summary>
    /// Encoding for display.
    /// </summary>
    public virtual String EncodingName => this.Encoding.WebName;

    /// <summary>
    /// Encoding setting value.
    /// </summary>
    public virtual String EncodingSetting => this.Encoding.WebName;

    /// <summary>
    /// Whether the user can change the encoding.
    /// </summary>
    public virtual bool CanChangeEncoding => false;

    /// <summary>
    /// IP address of the local user as the hub sees it.
    /// </summary>
    public String? OwnIp { get; protected set; }

    /// <summary>
    /// Number of online users.
    /// </summary>
    public Int32 UserCount
    {
        get
        {
            lock (this.UsersLock)
            {
                return this.Users.Count;
            }
        }
    }

    /// <summary>
    /// Total share of all online users.
    /// </summary>
    public Int64 TotalShare
    {
        get
        {
            lock (this.UsersLock)
            {
                return this.Users.Values.Sum(user => user.ShareSize);
            }
        }
    }

    /// <summary>
    /// Login options.
    /// </summary>
    protected HubConnectOptions Options { get; }

    /// <summary>
    /// Client data the hub reports.
    /// </summary>
    protected IClientContext Client { get; }

    /// <summary>
    /// Local port of the hub connection, or 0 while the hub is not connected. NAT traversal opens peer connections from this port.
    /// </summary>
    protected Int32 LocalPort => this._connection?.LocalEndPoint?.Port ?? 0;

    /// <summary>
    /// Method that returns whether a search of a user in passive mode is answered while this client is in passive mode too. Neither
    /// side can accept a connection, so a download after the search can only work through NAT traversal. The search is answered when
    /// the setting allows it, NAT traversal is on, the hub connection has a local port for it, and the user announces NAT traversal.
    /// </summary>
    protected bool CanAnswerPassiveSearch(HubUser? requester)
    {
        return this.Client.AnswerPassiveSearchesWithNatTraversal && this.Client.AllowNatTraversal && this.LocalPort > 0 && requester != null && requester.SupportsNatTraversal;
    }

    /// <summary>
    /// Whether the hub connection uses IPv6. An IPv4 connection on a socket that handles both address families
    /// has an IPv6 address that contains the IPv4 address, which does not count.
    /// </summary>
    protected bool IsIpv6Connection
    {
        get
        {
            IPAddress? address = this._connection?.RemoteEndPoint?.Address;
            return address != null && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && !address.IsIPv4MappedToIPv6;
        }
    }

    /// <summary>
    /// Local IP address of the hub connection.
    /// </summary>
    protected String? LocalIp => this._connection?.LocalEndPoint?.Address.MapToIPv4().ToString();

    /// <summary>
    /// Whether the hub is reached at a public IPv4 address, so it is a hub on the internet and not one in the local network.
    /// </summary>
    protected bool IsPublicHub
    {
        get
        {
            IPAddress? address = this._connection?.RemoteEndPoint?.Address;
            return address != null && PortMapper.IsPublicAddress(address.MapToIPv4().ToString());
        }
    }

    /// <summary>
    /// Address and port of the hub as this client is connected to it, "ip:port".
    /// </summary>
    public String EndPointText => this.RemoteEndPointText;

    /// <summary>
    /// Remote endpoint of the hub connection as "ip:port", used in NMDC search results.
    /// </summary>
    protected String RemoteEndPointText
    {
        get
        {
            System.Net.IPEndPoint? endPoint = this._connection?.RemoteEndPoint;
            if (endPoint == null)
            {
                return $"{this._address.Host}:{this._address.Port}";
            }
            return $"{endPoint.Address.MapToIPv4()}:{endPoint.Port}";
        }
    }

    /// <summary>
    /// Users keyed by nick on NMDC and by SID on ADC.
    /// </summary>
    protected Dictionary<String, HubUser> Users { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Lock that guards Users.
    /// </summary>
    protected Lock UsersLock { get; } = new();

    /// <summary>
    /// Number of redirects in a row that are followed at once. Later redirects wait for the reconnect pause.
    /// </summary>
    internal const Int32 MaxRedirectsInRow = 3;

    private static readonly TimeSpan _keepAliveInterval = TimeSpan.FromSeconds(120);
    // Time a session must stay logged in before the reconnect pause and the redirect count start again.
    private static readonly TimeSpan _stableSessionTime = TimeSpan.FromMinutes(2);
    private readonly Lock _runSync = new();
    private HubAddress _address;
    private LineConnection? _connection;
    private readonly List<UserCommand> _userCommands = [];
    private readonly Lock _userCommandsLock = new();
    private CancellationTokenSource? _cancellation;
    private Task? _runTask;
    private Int32 _reconnectAttempt;
    private bool _redirectPending;
    private bool _redirectWaits;
    private Int32 _redirectsInRow;
    private bool _stopReconnect;
}
