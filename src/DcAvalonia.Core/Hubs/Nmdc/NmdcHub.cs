using System.Globalization;
using System.Text;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs.Adc;
using DcAvalonia.Core.Search;
using DcAvalonia.Core.Settings;
using DcAvalonia.Core.Share;

namespace DcAvalonia.Core.Hubs.Nmdc;

/// <summary>
/// Class that connects to an NMDC hub: login, user list, chat, private messages, search and peer connection requests.
/// </summary>
public sealed class NmdcHub : HubBase
{
    /// <summary>
    /// Constructor that picks the text encoding of the hub.
    /// </summary>
    public NmdcHub(HubConnectOptions options, HubAddress address, IClientContext client) : base(options, address, client)
    {
        String encodingName = options.Encoding.Length > 0 ? options.Encoding : client.DefaultNmdcEncoding;
        this._codec = this.CreateCodec(encodingName);
        this._password = options.Password;
    }

    /// <summary>
    /// Method that returns the encoding for a setting value. "auto" gives the regional 8-bit code page.
    /// </summary>
    public static Encoding ResolveEncoding(String name)
    {
        bool isAuto = name.Length == 0 || String.Equals(name, NmdcTextCodec.AutoName, StringComparison.OrdinalIgnoreCase);
        if (isAuto)
        {
            return NmdcTextCodec.GetRegionalFallback();
        }
        return NmdcTextCodec.Resolve(name);
    }

    /// <summary>
    /// Method that switches the text encoding. It applies to lines that arrive after the call.
    /// </summary>
    public override void SetEncoding(String name)
    {
        this._codec = this.CreateCodec(name);
        this.AddStatus($"Text encoding set to {this._codec.DisplayName}.", ChatStatusKind.Encoding);
        this.RaiseInfoChanged();
    }

    /// <summary>
    /// Method that sends a line to the main chat.
    /// </summary>
    public override Task SendChatAsync(String text)
    {
        return this.SendLineAsync($"<{this.OwnNick}> {NmdcEscaping.Escape(text)}");
    }

    /// <summary>
    /// Method that sends a private message.
    /// </summary>
    public override Task SendPrivateAsync(HubUser user, String text)
    {
        String escaped = NmdcEscaping.Escape(text);
        return this.SendLineAsync($"$To: {user.Nick} From: {this.OwnNick} $<{this.OwnNick}> {escaped}");
    }

    /// <summary>
    /// Method that sends the password after $GetPass.
    /// </summary>
    public override Task SubmitPasswordAsync(String password)
    {
        this._password = password;
        this.SetState(HubState.Handshake);
        return this.SendLineAsync($"$MyPass {NmdcEscaping.Escape(password)}");
    }

    /// <summary>
    /// Method that sends a search. Active mode asks for UDP results, passive mode for results through the hub.
    /// </summary>
    public override Task SendSearchAsync(SearchQuery query)
    {
        if (this.State != HubState.Connected)
        {
            return Task.CompletedTask;
        }
        String who = this.IsActiveMode ? $"{this.GetOwnIp()}:{this.Client.UdpPort}" : $"Hub:{this.OwnNick}";
        String line = NmdcSearchParser.BuildSearch(query, who);
        return this.SendLineAsync(line);
    }

    /// <summary>
    /// Method that sends $SR lines for the matches, through the hub for passive searches and over UDP for active ones.
    /// </summary>
    public override async Task SendSearchResultsAsync(IncomingSearch search, IReadOnlyList<ShareMatch> matches)
    {
        String hubEndPoint = this.RemoteEndPointText;
        String? target = search.IsPassive ? search.RequesterNick : null;
        foreach (ShareMatch match in matches)
        {
            String line = NmdcSearchParser.BuildResult(this.OwnNick, match, this.Client.FreeSlots, this.Client.UploadSlots, this.Name, hubEndPoint, target);
            if (search.IsPassive)
            {
                await this.SendLineAsync(line).ConfigureAwait(false);
                continue;
            }
            Byte[] data = this._codec.Encode($"{line}|");
            await this.Client.SendUdpAsync(search.ReplyHost, search.ReplyPort, data).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that sends the ADC command UPSR over UDP to an active user, as other NMDC clients with partial file sharing do.
    /// It carries the nick (NI) and the hub (HI), which tell the other client who sent it. NMDC has no such command through the hub,
    /// so nothing is sent to passive users.
    /// </summary>
    public override async Task SendPartialResultAsync(HubUser? user, String replyHost, Int32 replyPort, String tth, IReadOnlyList<(Int32 Start, Int32 End)> blocks, bool wantsReply)
    {
        if (replyHost.Length == 0 || replyPort <= 0)
        {
            return;
        }
        AdcCommand command = new()
        {
            Type = 'U',
            Name = "PSR",
            Cid = this.Client.Cid,
        };
        command.AddNamed("NI", this.OwnNick);
        AdcHub.AddPartialFields(command, this.EndPointText, wantsReply && this.IsActiveMode ? this.Client.UdpPort : 0, tth, blocks);
        Byte[] data = Encoding.UTF8.GetBytes($"{command}\n");
        await this.Client.SendUdpAsync(replyHost, replyPort, data).ConfigureAwait(false);
    }

    /// <summary>
    /// Method that sends $ConnectToMe in active mode and $RevConnectToMe in passive mode.
    /// </summary>
    public override Task RequestPeerConnectionAsync(HubUser user, String token)
    {
        if (this.IsActiveMode)
        {
            return this.SendLineAsync($"$ConnectToMe {user.Nick} {this.GetOwnIp()}:{this.Client.TcpPort}{this.GetSecureSuffix(user)}");
        }
        return this.SendLineAsync($"$RevConnectToMe {this.OwnNick} {user.Nick}");
    }

    /// <summary>
    /// Method that sends a command the hub defined. The values are escaped before they are put into the text,
    /// so a nick or a typed line cannot add a '|' and with it a second command.
    /// </summary>
    public override Task SendUserCommandAsync(UserCommand command, HubUser? user, IReadOnlyDictionary<String, String> answers)
    {
        String text = UserCommandText.Expand(command.Text, name => NmdcEscaping.Escape(this.GetUserCommandValue(name, user, answers)));
        if (!text.EndsWith('|'))
        {
            text = $"{text}|";
        }
        return this.SendRawAsync(this.Encoding.GetBytes(text));
    }

    /// <summary>
    /// Method that returns the "S" that follows the port in $ConnectToMe when the connection is to be encrypted,
    /// which is the case when both clients support TLS. Otherwise it returns an empty text.
    /// </summary>
    private String GetSecureSuffix(HubUser? user)
    {
        bool useTls = user != null && user.SupportsTls && this.Client.TlsIdentity != null;
        return useTls ? "S" : String.Empty;
    }

    /// <summary>
    /// Method that sends $MyINFO when it differs from the last one sent.
    /// </summary>
    public override Task SendIdentityAsync()
    {
        if (!this._loggedIn)
        {
            return Task.CompletedTask;
        }
        String description = this.Options.Description.Length > 0 ? this.Options.Description : this.Client.Description;
        String line = NmdcMyInfo.Build(this.OwnNick, description, this.Client.Email, this.Client.ShareSize, this.Client, this.IsActiveMode);
        if (line == this._lastMyInfo)
        {
            return Task.CompletedTask;
        }
        this._lastMyInfo = line;
        return this.SendLineAsync(line);
    }

    /// <summary>
    /// Method that waits for the hub, since an NMDC hub speaks first with $Lock.
    /// </summary>
    protected override Task OnConnectedAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    /// <summary>
    /// Method that clears the login state before a new connection.
    /// </summary>
    protected override void ResetSession()
    {
        base.ResetSession();
        this._loggedIn = false;
        this._lastMyInfo = null;
    }

    /// <summary>
    /// Method that dispatches one hub line to its handler.
    /// </summary>
    protected override async Task HandleLineAsync(Byte[] line, CancellationToken cancellationToken)
    {
        bool isLock = line.AsSpan().StartsWith("$Lock "u8);
        if (isLock)
        {
            await this.HandleLockAsync(line).ConfigureAwait(false);
            return;
        }
        String text = this._codec.Decode(line);
        this.LogTraffic("<<", text);
        if (text[0] == '<')
        {
            this.HandleChat(text);
            return;
        }
        if (text[0] != '$')
        {
            this.AddStatus(NmdcEscaping.Unescape(text), ChatStatusKind.HubMessage);
            return;
        }
        Int32 space = text.IndexOf(' ');
        String command = space < 0 ? text : text.Substring(0, space);
        String argument = space < 0 ? String.Empty : text.Substring(space + 1);
        switch (command)
        {
            case "$HubName":
                this.SetHubName(NmdcEscaping.Unescape(argument));
                break;
            case "$HubTopic":
                this.SetTopic(NmdcEscaping.Unescape(argument));
                break;
            case "$GetPass":
                await this.HandleGetPassAsync().ConfigureAwait(false);
                break;
            case "$BadPass":
                this.AddStatus("The hub rejected the password.", ChatStatusKind.HubMessage);
                this.StopReconnecting();
                break;
            case "$ValidateDenide":
                this.AddStatus($"The nick {this.OwnNick} is taken or not allowed on this hub.", ChatStatusKind.HubMessage);
                this.StopReconnecting();
                break;
            case "$HubIsFull":
                this.AddStatus("The hub is full.", ChatStatusKind.HubMessage);
                break;
            case "$Hello":
                await this.HandleHelloAsync(argument).ConfigureAwait(false);
                break;
            case "$LogedIn":
                this.IsOperator = true;
                break;
            case "$MyINFO":
                this.HandleMyInfo(text);
                break;
            case "$NickList":
                this.HandleNickList(argument);
                break;
            case "$OpList":
                this.HandleFlagList(argument, true);
                break;
            case "$BotList":
                this.HandleFlagList(argument, false);
                break;
            case "$Quit":
                this.RemoveUser(argument);
                break;
            case "$To:":
                this.HandlePrivate(argument);
                break;
            case "$Search":
                this.HandleSearch(argument);
                break;
            case "$SR":
                this.HandleSearchResult(text);
                break;
            case "$UserCommand":
                this.HandleUserCommand(argument);
                break;
            case "$ZOn":
                this.StartCompressedInput();
                break;
            case "$ConnectToMe":
                await this.HandleConnectToMeAsync(argument).ConfigureAwait(false);
                break;
            case "$RevConnectToMe":
                await this.HandleRevConnectToMeAsync(argument).ConfigureAwait(false);
                break;
            case "$ForceMove":
                await this.RedirectAsync(argument).ConfigureAwait(false);
                break;
            case "$UserIP":
                this.HandleUserIp(argument);
                break;
        }
    }

    /// <summary>
    /// Method that answers $Lock with $Supports, $Key and $ValidateNick.
    /// </summary>
    private async Task HandleLockAsync(Byte[] line)
    {
        Byte[] lockBytes = NmdcLockKey.ExtractLock(line);
        Byte[] key = NmdcLockKey.ComputeKey(lockBytes);
        List<Byte> output = [];
        bool isExtended = NmdcLockKey.IsExtended(lockBytes);
        if (isExtended)
        {
            // ZPipe0 tells the hub that it may send a group of lines as one zlib stream after the line $ZOn.
            String compression = this.Client.AllowHubCompression ? " ZPipe0" : String.Empty;
            // UserCommand tells the hub that it may define menu entries.
            String userCommands = this.Client.AllowHubUserCommands ? " UserCommand" : String.Empty;
            output.AddRange(Encoding.ASCII.GetBytes($"$Supports NoGetINFO NoHello UserIP2 TTHSearch{compression}{userCommands}|"));
        }
        output.AddRange(Encoding.ASCII.GetBytes("$Key "));
        output.AddRange(key);
        output.AddRange(Encoding.ASCII.GetBytes("|"));
        output.AddRange(this._codec.Encode($"$ValidateNick {this.OwnNick}|"));
        await this.SendRawAsync(output.ToArray()).ConfigureAwait(false);
    }

    /// <summary>
    /// Method that sends the stored password or asks the UI for one.
    /// </summary>
    private async Task HandleGetPassAsync()
    {
        if (this._password.Length == 0)
        {
            this.RaisePasswordRequested();
            return;
        }
        this.IsRegistered = true;
        await this.SendLineAsync($"$MyPass {NmdcEscaping.Escape(this._password)}").ConfigureAwait(false);
    }

    /// <summary>
    /// Method that finishes the login when the hub greets the local nick, and adds other users when it greets them.
    /// </summary>
    private async Task HandleHelloAsync(String nick)
    {
        if (nick != this.OwnNick)
        {
            HubUser? existing = this.GetUser(nick);
            if (existing == null)
            {
                this.UpdateUser(new HubUser { Key = nick, Nick = nick, });
            }
            return;
        }
        if (this._loggedIn)
        {
            return;
        }
        this._loggedIn = true;
        await this.SendLineAsync("$Version 1,0091").ConfigureAwait(false);
        await this.SendLineAsync("$GetNickList").ConfigureAwait(false);
        await this.SendIdentityAsync().ConfigureAwait(false);
        this.SetState(HubState.Connected);
        this.AddStatus("Logged in.", ChatStatusKind.Connection);
    }

    /// <summary>
    /// Method that parses a main chat line "&lt;nick&gt; text".
    /// </summary>
    private void HandleChat(String text)
    {
        Int32 nickEnd = text.IndexOf("> ", StringComparison.Ordinal);
        if (nickEnd < 0)
        {
            this.AddStatus(NmdcEscaping.Unescape(text), ChatStatusKind.HubMessage);
            return;
        }
        String nick = text.Substring(1, nickEnd - 1);
        String body = NmdcEscaping.Unescape(text.Substring(nickEnd + 2));
        bool isAction = body.StartsWith("/me ", StringComparison.Ordinal);
        HubUser? sender = this.GetUser(nick);
        ChatMessage message = new()
        {
            Nick = nick,
            Text = isAction ? body.Substring(4) : body,
            Kind = isAction ? ChatMessageKind.Action : ChatMessageKind.Chat,
            IsSelf = nick == this.OwnNick,
            IsFromOperator = sender?.IsOperator ?? false,
        };
        this.RaiseChat(message);
    }

    /// <summary>
    /// Method that parses a private message "to From: nick $&lt;nick&gt; text".
    /// </summary>
    private void HandlePrivate(String argument)
    {
        Int32 fromStart = argument.IndexOf(" From: ", StringComparison.Ordinal);
        if (fromStart < 0)
        {
            return;
        }
        String afterFrom = argument.Substring(fromStart + 7);
        Int32 fromEnd = afterFrom.IndexOf(" $", StringComparison.Ordinal);
        if (fromEnd < 0)
        {
            return;
        }
        String fromNick = afterFrom.Substring(0, fromEnd);
        if (fromNick == this.OwnNick)
        {
            return;
        }
        String chatPart = afterFrom.Substring(fromEnd + 2);
        Int32 senderEnd = chatPart.IndexOf("> ", StringComparison.Ordinal);
        String senderNick = senderEnd > 1 ? chatPart.Substring(1, senderEnd - 1) : fromNick;
        String body = senderEnd > 1 ? chatPart.Substring(senderEnd + 2) : chatPart;
        body = NmdcEscaping.Unescape(body);
        bool isAction = body.StartsWith("/me ", StringComparison.Ordinal);
        HubUser user = this.GetUser(fromNick) ?? new HubUser { Key = fromNick, Nick = fromNick, };
        ChatMessage message = new()
        {
            Nick = senderNick,
            Text = isAction ? body.Substring(4) : body,
            Kind = isAction ? ChatMessageKind.Action : ChatMessageKind.Chat,
            IsFromOperator = user.IsOperator,
        };
        this.RaisePrivate(user, message);
    }

    /// <summary>
    /// Method that stores the data from a $MyINFO line.
    /// </summary>
    private void HandleMyInfo(String text)
    {
        HubUser parsed = new();
        bool status = NmdcMyInfo.Parse(text, parsed);
        if (!status)
        {
            return;
        }
        HubUser user = this.GetUser(parsed.Nick) ?? new HubUser();
        user.Key = parsed.Nick;
        user.Nick = parsed.Nick;
        user.Description = parsed.Description;
        user.Client = parsed.Client;
        user.Connection = parsed.Connection;
        user.Email = parsed.Email;
        user.ShareSize = parsed.ShareSize;
        user.Slots = parsed.Slots;
        user.IsActive = parsed.IsActive;
        user.IsAway = parsed.IsAway;
        user.SupportsTls = parsed.SupportsTls;
        user.SupportsNatTraversal = parsed.SupportsNatTraversal;
        user.IsSelf = parsed.Nick == this.OwnNick;
        this.UpdateUser(user);
    }

    /// <summary>
    /// Method that adds users from "$NickList a$$b$$".
    /// </summary>
    private void HandleNickList(String argument)
    {
        foreach (String nick in argument.Split("$$", StringSplitOptions.RemoveEmptyEntries))
        {
            HubUser? existing = this.GetUser(nick);
            if (existing != null)
            {
                continue;
            }
            HubUser user = new()
            {
                Key = nick,
                Nick = nick,
                IsSelf = nick == this.OwnNick,
            };
            this.UpdateUser(user);
        }
    }

    /// <summary>
    /// Method that marks users from $OpList as operators or users from $BotList as bots.
    /// </summary>
    private void HandleFlagList(String argument, bool isOperatorList)
    {
        foreach (String nick in argument.Split("$$", StringSplitOptions.RemoveEmptyEntries))
        {
            HubUser user = this.GetUser(nick) ?? new HubUser { Key = nick, Nick = nick, };
            if (isOperatorList)
            {
                user.IsOperator = true;
            }
            else
            {
                user.IsBot = true;
            }
            if (nick == this.OwnNick && isOperatorList)
            {
                this.IsOperator = true;
            }
            this.UpdateUser(user);
        }
    }

    /// <summary>
    /// Method that raises SearchRequested for searches the local user can answer.
    /// </summary>
    private void HandleSearch(String argument)
    {
        IncomingSearch? search = NmdcSearchParser.ParseSearch(argument, this);
        if (search == null)
        {
            return;
        }
        if (search.IsPassive && search.RequesterNick == this.OwnNick)
        {
            return;
        }
        // Two passive users can connect to each other only through NAT traversal, so a search is answered only when both support it.
        if (search.IsPassive && !this.IsActiveMode && !this.CanAnswerPassiveSearch(this.GetUser(search.RequesterNick)))
        {
            return;
        }
        this.RaiseSearchRequested(search);
    }

    /// <summary>
    /// Method that raises SearchResultReceived for a passive result the hub forwarded.
    /// </summary>
    private void HandleSearchResult(String text)
    {
        String hubEndPoint = String.Empty;
        SearchResult? result = NmdcSearchParser.ParseResult(text, out hubEndPoint);
        if (result == null)
        {
            return;
        }
        result.Hub = this;
        this.RaiseSearchResult(result);
    }

    /// <summary>
    /// Method that reads "$UserCommand type context title$text". Type 1 and 2 define a menu entry, type 255 removes
    /// the entries of the named places, and type 0 is a separator line, which the list of entries does not show.
    /// In the title a '\' separates the names of sub-menus.
    /// </summary>
    private void HandleUserCommand(String argument)
    {
        String[] head = argument.Split(' ', 3);
        Int32 type = 0;
        Int32 contextValue = 0;
        bool status = head.Length >= 2 && this.Client.AllowHubUserCommands;
        status = status && Int32.TryParse(head[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out type);
        status = status && Int32.TryParse(head[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out contextValue);
        if (!status)
        {
            return;
        }
        UserCommandContext contexts = (UserCommandContext)contextValue & UserCommandContext.All;
        if (type == 255)
        {
            this.RemoveUserCommands(contexts, null);
            return;
        }
        Int32 split = head.Length == 3 ? head[2].IndexOf('$') : -1;
        bool isEntry = (type == 1 || type == 2) && split > 0;
        if (!isEntry)
        {
            return;
        }
        String[] titleParts = NmdcEscaping.Unescape(head[2].Substring(0, split)).Split('\\', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        UserCommand command = new()
        {
            Title = String.Join(" / ", titleParts),
            Text = NmdcEscaping.Unescape(head[2].Substring(split + 1)),
            Contexts = contexts,
            IsOncePerUser = type == 2,
        };
        this.AddUserCommand(command);
    }

    /// <summary>
    /// Method that raises PeerConnectionRequested for "$ConnectToMe nick ip:port". Letters after the port change the meaning:
    /// S asks for TLS. N starts NAT traversal and is followed by the nick of the sender: this client connects from the port
    /// of its hub connection and answers with the same line and an R. R is that answer: this client connects too and waits for the handshake.
    /// </summary>
    private async Task HandleConnectToMeAsync(String argument)
    {
        String[] parts = argument.Split(' ');
        if (parts.Length < 2)
        {
            return;
        }
        String endPoint = parts[1];
        Int32 colon = endPoint.LastIndexOf(':');
        if (colon <= 0)
        {
            return;
        }
        String portText = endPoint.Substring(colon + 1);
        Char[] digitChars = portText
            .TakeWhile(Char.IsDigit)
            .ToArray();
        String digits = new(digitChars);
        String letters = portText.Substring(digits.Length);
        bool useTls = letters.EndsWith('S');
        String kind = letters.TrimEnd('S');
        Int32 port = 0;
        bool status = Int32.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out port);
        if (!status)
        {
            return;
        }
        bool isTraversal = kind == "N" || kind == "R";
        if (isTraversal && (!this.Client.AllowNatTraversal || this.LocalPort == 0 || (kind == "N" && parts.Length < 3)))
        {
            return;
        }
        PeerConnectionRequest request = new()
        {
            Hub = this,
            Host = endPoint.Substring(0, colon),
            Port = port,
            UseTls = useTls,
            LocalPort = isTraversal ? this.LocalPort : 0,
            AcceptsHandshake = kind == "R",
            // The NAT traversal request names its sender as the third field, so a failure can be shown for that user.
            User = kind == "N" ? this.GetUser(parts[2]) : null,
        };
        this.RaisePeerConnectionRequested(request);
        if (kind == "N")
        {
            String secure = useTls && this.Client.TlsIdentity != null ? "S" : String.Empty;
            await this.SendLineAsync($"$ConnectToMe {parts[2]} {this.GetOwnIp()}:{this.LocalPort}R{secure}").ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that answers "$RevConnectToMe nick us" with $ConnectToMe when the local user is active.
    /// </summary>
    private async Task HandleRevConnectToMeAsync(String argument)
    {
        String[] parts = argument.Split(' ');
        if (parts.Length < 2)
        {
            return;
        }
        String nick = parts[0];
        if (!this.IsActiveMode)
        {
            // Both sides are passive. When the asking user announces NAT traversal, it gets the port of the own hub connection
            // and the own nick, which starts the traversal.
            HubUser? requester = this.GetUser(nick);
            bool canTraverse = this.Client.AllowNatTraversal && requester != null && requester.SupportsNatTraversal && this.LocalPort > 0;
            if (canTraverse)
            {
                await this.SendLineAsync($"$ConnectToMe {nick} {this.GetOwnIp()}:{this.LocalPort}N{this.GetSecureSuffix(requester)} {this.OwnNick}").ConfigureAwait(false);
            }
            return;
        }
        String suffix = this.GetSecureSuffix(this.GetUser(nick));
        await this.SendLineAsync($"$ConnectToMe {nick} {this.GetOwnIp()}:{this.Client.TcpPort}{suffix}").ConfigureAwait(false);
    }

    /// <summary>
    /// Method that reads IP addresses from "$UserIP nick ip$$". Hubs send the own address, and some send the addresses of other users.
    /// </summary>
    private void HandleUserIp(String argument)
    {
        foreach (String entry in argument.Split("$$", StringSplitOptions.RemoveEmptyEntries))
        {
            String[] parts = entry.Split(' ');
            if (parts.Length < 2)
            {
                continue;
            }
            HubUser? user = this.GetUser(parts[0]);
            if (user != null)
            {
                user.Ip = parts[1];
                this.UpdateUser(user);
            }
            if (parts[0] == this.OwnNick)
            {
                this.OwnIp = parts[1];
            }
        }
    }

    /// <summary>
    /// Method that returns the IP address for $ConnectToMe and active searches: the address from the settings or the router, the
    /// address this hub reported in $UserIP, the address another hub reported, and last the local address of the hub connection.
    /// The address of another hub is used only for a hub on the internet. Without it, a passive client behind a router answered a
    /// NAT traversal request with its address in the local network, which the other client cannot reach.
    /// </summary>
    private String GetOwnIp()
    {
        return ChooseOwnIp(this.Client.ExternalIp, this.OwnIp, this.Client.ReportedIp, this.IsPublicHub, this.LocalIp);
    }

    /// <summary>
    /// Method that picks the address for GetOwnIp from the address of the settings or router, the address this hub reported, the
    /// address another hub reported, whether this hub is on the internet, and the local address of the hub connection.
    /// </summary>
    internal static String ChooseOwnIp(String externalIp, String? hubReportedIp, String otherHubReportedIp, bool isPublicHub, String? localIp)
    {
        if (externalIp.Length > 0)
        {
            return externalIp;
        }
        if (hubReportedIp != null)
        {
            return hubReportedIp;
        }
        if (otherHubReportedIp.Length > 0 && isPublicHub)
        {
            return otherHubReportedIp;
        }
        return localIp ?? "127.0.0.1";
    }

    /// <summary>
    /// Method that creates a codec and reports what automatic mode detects.
    /// </summary>
    private NmdcTextCodec CreateCodec(String name)
    {
        NmdcTextCodec codec = new(name);
        codec.Detected += this.OnEncodingDetected;
        return codec;
    }

    /// <summary>
    /// Method that shows the detected encoding in the chat and the hub header.
    /// </summary>
    private void OnEncodingDetected(Object? sender, EventArgs args)
    {
        if (sender is not NmdcTextCodec codec || codec != this._codec)
        {
            return;
        }
        if (codec.IsLocked)
        {
            this.AddStatus($"Detected text encoding {codec.Encoding.WebName}. It can be changed in the hub header.", ChatStatusKind.Encoding);
        }
        this.RaiseInfoChanged();
    }

    /// <summary>
    /// Text encoding used for sending.
    /// </summary>
    public override Encoding Encoding => this._codec.Encoding;

    /// <summary>
    /// Encoding for display, for example "Auto: windows-1251".
    /// </summary>
    public override String EncodingName => this._codec.DisplayName;

    /// <summary>
    /// Encoding setting value: "auto" or an encoding name.
    /// </summary>
    public override String EncodingSetting => this._codec.SettingName;

    /// <summary>
    /// Whether the user can change the encoding, which is true for NMDC hubs.
    /// </summary>
    public override bool CanChangeEncoding => true;

    /// <summary>
    /// Whether the client is in active mode on this hub. NMDC has no form for IPv6 addresses in connection requests,
    /// so on a hub reached over IPv6 the client works in passive mode.
    /// </summary>
    private bool IsActiveMode => this.Client.Mode == ConnectionMode.Active && !this.IsIpv6Connection;

    private NmdcTextCodec _codec;
    private String _password;
    private bool _loggedIn;
    private String? _lastMyInfo;
}
