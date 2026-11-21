using System.Globalization;
using System.Text;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hashing;
using DcAvalonia.Core.Net;
using DcAvalonia.Core.Search;
using DcAvalonia.Core.Settings;
using DcAvalonia.Core.Share;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.Core.Hubs.Adc;

/// <summary>
/// Class that connects to an ADC hub: login, user list, chat, private messages, search and peer connection requests.
/// </summary>
public sealed class AdcHub : HubBase
{
    /// <summary>
    /// Protocol name for plain ADC peer connections.
    /// </summary>
    public const String PeerProtocol = "ADC/1.0";

    /// <summary>
    /// Protocol name for TLS ADC peer connections.
    /// </summary>
    public const String SecurePeerProtocol = "ADCS/0.10";

    /// <summary>
    /// Constructor that stores the login options.
    /// </summary>
    public AdcHub(HubConnectOptions options, HubAddress address, IClientContext client) : base(options, address, client)
    {
        this._password = options.Password;
    }

    /// <summary>
    /// Method that turns a RES command into a search result. The user may be null for results from unknown CIDs.
    /// </summary>
    public static SearchResult ParseResult(AdcCommand command, HubUser? user)
    {
        String fileName = command.GetNamed("FN") ?? String.Empty;
        Int64 size = 0;
        Int64.TryParse(command.GetNamed("SI"), NumberStyles.Integer, CultureInfo.InvariantCulture, out size);
        Int32 freeSlots = 0;
        Int32.TryParse(command.GetNamed("SL"), NumberStyles.Integer, CultureInfo.InvariantCulture, out freeSlots);
        SearchResult result = new()
        {
            Nick = user?.Nick ?? String.Empty,
            Cid = user?.Cid ?? command.Cid,
            Path = fileName.Replace('\\', '/').Trim('/'),
            IsDirectory = fileName.EndsWith('/'),
            Size = size,
            FreeSlots = freeSlots,
            TotalSlots = user?.Slots ?? 0,
            Tth = command.GetNamed("TR") ?? String.Empty,
            Token = command.GetNamed("TO") ?? String.Empty,
        };
        return result;
    }

    /// <summary>
    /// Method that sends a line to the main chat. A line that starts with /me is sent as an action.
    /// </summary>
    public override Task SendChatAsync(String text)
    {
        if (this._sid.Length == 0)
        {
            return Task.CompletedTask;
        }
        bool isAction = text.StartsWith("/me ", StringComparison.Ordinal);
        AdcCommand command = new()
        {
            Type = 'B',
            Name = "MSG",
            Sid = this._sid,
        };
        command.Parameters.Add(isAction ? text.Substring(4) : text);
        if (isAction)
        {
            command.AddNamed("ME", "1");
        }
        return this.SendLineAsync(command.ToString());
    }

    /// <summary>
    /// Method that sends a private message.
    /// </summary>
    public override Task SendPrivateAsync(HubUser user, String text)
    {
        if (this._sid.Length == 0)
        {
            return Task.CompletedTask;
        }
        AdcCommand command = new()
        {
            Type = 'E',
            Name = "MSG",
            Sid = this._sid,
            TargetSid = user.Sid,
        };
        command.Parameters.Add(text);
        command.AddNamed("PM", this._sid);
        return this.SendLineAsync(command.ToString());
    }

    /// <summary>
    /// Method that sends the password after the hub sent GPA.
    /// </summary>
    public override Task SubmitPasswordAsync(String password)
    {
        this._password = password;
        if (this._passwordSalt == null)
        {
            return Task.CompletedTask;
        }
        this.SetState(HubState.Handshake);
        return this.SendPasswordAsync();
    }

    /// <summary>
    /// Method that sends a search. In passive mode the search only goes to active users, since passive users cannot connect to each other.
    /// </summary>
    public override Task SendSearchAsync(SearchQuery query)
    {
        if (this.State != HubState.Connected)
        {
            return Task.CompletedTask;
        }
        AdcCommand command = this.IsActiveMode ? new AdcCommand { Type = 'B', Name = "SCH", Sid = this._sid, } : new AdcCommand { Type = 'F', Name = "SCH", Sid = this._sid, Features = "+TCP4", };
        if (query.Tth != null)
        {
            command.AddNamed("TR", query.Tth);
        }
        foreach (String term in query.Terms)
        {
            command.AddNamed("AN", term);
        }
        foreach (String term in query.ExcludedTerms)
        {
            command.AddNamed("NO", term);
        }
        foreach (String extension in query.Extensions)
        {
            command.AddNamed("EX", extension);
        }
        if (query.MinSize != null)
        {
            command.AddNamed("GE", query.MinSize.Value.ToString(CultureInfo.InvariantCulture));
        }
        if (query.MaxSize != null)
        {
            command.AddNamed("LE", query.MaxSize.Value.ToString(CultureInfo.InvariantCulture));
        }
        if (query.FileType == SearchFileType.Directory)
        {
            command.AddNamed("TY", "2");
        }
        command.AddNamed("TO", query.Token);
        return this.SendLineAsync(command.ToString());
    }

    /// <summary>
    /// Method that answers a search with RES commands, over UDP to active users and through the hub to passive ones.
    /// </summary>
    public override async Task SendSearchResultsAsync(IncomingSearch search, IReadOnlyList<ShareMatch> matches)
    {
        foreach (ShareMatch match in matches)
        {
            AdcCommand command = search.IsPassive ? new AdcCommand { Type = 'D', Name = "RES", Sid = this._sid, TargetSid = search.RequesterSid, } : new AdcCommand { Type = 'U', Name = "RES", Cid = this.Client.Cid, };
            String fileName = match.IsDirectory ? $"/{match.VirtualPath}/" : $"/{match.VirtualPath}";
            command.AddNamed("FN", fileName);
            command.AddNamed("SI", match.Size.ToString(CultureInfo.InvariantCulture));
            command.AddNamed("SL", this.Client.FreeSlots.ToString(CultureInfo.InvariantCulture));
            if (!match.IsDirectory)
            {
                command.AddNamed("TR", match.Tth);
            }
            if (search.Query.Token.Length > 0)
            {
                command.AddNamed("TO", search.Query.Token);
            }
            if (search.IsPassive)
            {
                await this.SendLineAsync(command.ToString()).ConfigureAwait(false);
                continue;
            }
            Byte[] data = Encoding.UTF8.GetBytes($"{command}\n");
            await this.Client.SendUdpAsync(search.ReplyHost, search.ReplyPort, data).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that sends PSR: as UPSR over UDP when an address is given or the user is active, otherwise as DPSR through the hub.
    /// </summary>
    public override async Task SendPartialResultAsync(HubUser? user, String replyHost, Int32 replyPort, String tth, IReadOnlyList<(Int32 Start, Int32 End)> blocks, bool wantsReply)
    {
        (String Host, Int32 Port) udp = (replyHost, replyPort);
        if ((udp.Host.Length == 0 || udp.Port <= 0) && user != null && user.IsActive)
        {
            udp = this.GetUdpAddress(user);
        }
        bool useUdp = udp.Host.Length > 0 && udp.Port > 0;
        if (!useUdp && (user == null || this._sid.Length == 0))
        {
            return;
        }
        AdcCommand command = useUdp ? new AdcCommand { Type = 'U', Name = "PSR", Cid = this.Client.Cid, } : new AdcCommand { Type = 'D', Name = "PSR", Sid = this._sid, TargetSid = user!.Sid, };
        AddPartialFields(command, this.EndPointText, wantsReply && this.IsActiveMode ? this.Client.UdpPort : 0, tth, blocks);
        if (!useUdp)
        {
            await this.SendLineAsync(command.ToString()).ConfigureAwait(false);
            return;
        }
        Byte[] data = Encoding.UTF8.GetBytes($"{command}\n");
        await this.Client.SendUdpAsync(udp.Host, udp.Port, data).ConfigureAwait(false);
    }

    /// <summary>
    /// Method that adds the fields of PSR: HI the hub, U4 the UDP port for an answer or 0, TR the TTH, PC the number of ranges
    /// and PI the ranges. NMDC hubs send the same command over UDP with NI, the nick, in front.
    /// </summary>
    internal static void AddPartialFields(AdcCommand command, String hubEndPoint, Int32 replyPort, String tth, IReadOnlyList<(Int32 Start, Int32 End)> blocks)
    {
        command.AddNamed("HI", hubEndPoint);
        command.AddNamed("U4", replyPort.ToString(CultureInfo.InvariantCulture));
        command.AddNamed("TR", tth);
        command.AddNamed("PC", blocks.Count.ToString(CultureInfo.InvariantCulture));
        command.AddNamed("PI", BlockRanges.Format(blocks));
    }

    /// <summary>
    /// Method that reads the fields TR, PI and U4 of a PSR command. It returns null when the TTH or the ranges are not valid.
    /// The count in PC is not checked, since clients write different numbers there; the ranges in PI decide.
    /// </summary>
    internal static (String Tth, List<(Int32 Start, Int32 End)> Blocks, Int32 ReplyPort)? ReadPartialFields(AdcCommand command)
    {
        String tth = command.GetNamed("TR") ?? String.Empty;
        List<(Int32 Start, Int32 End)>? blocks = BlockRanges.Parse(command.GetNamed("PI") ?? String.Empty);
        if (!Base32.IsValid(tth, TigerHash.HashSize) || blocks == null)
        {
            return null;
        }
        Int32 replyPort = 0;
        Int32.TryParse(command.GetNamed("U4"), NumberStyles.None, CultureInfo.InvariantCulture, out replyPort);
        return (tth, blocks, replyPort);
    }

    /// <summary>
    /// Method that reads a DPSR the hub forwarded and raises PartialResultReceived.
    /// </summary>
    private void HandlePartialResult(AdcCommand command)
    {
        HubUser? user = this.GetUser(command.Sid);
        (String Tth, List<(Int32 Start, Int32 End)> Blocks, Int32 ReplyPort)? fields = ReadPartialFields(command);
        if (user == null || user.IsSelf || fields == null)
        {
            return;
        }
        this.RaisePartialResult(new PartialSearchResult
        {
            Hub = this,
            User = user,
            Tth = fields.Value.Tth,
            Blocks = fields.Value.Blocks,
            ReplyPort = fields.Value.ReplyPort,
        });
    }

    /// <summary>
    /// Method that sends CTM in active mode and RCM in passive mode.
    /// </summary>
    public override Task RequestPeerConnectionAsync(HubUser user, String token)
    {
        // The connection is encrypted when both clients support it.
        String protocol = user.SupportsTls && this.Client.TlsIdentity != null ? SecurePeerProtocol : PeerProtocol;
        // A user without an IPv6 address cannot connect to a client that accepts connections over IPv6 only, so that user is asked to accept instead.
        bool canAccept = this.IsActiveMode && (!this.IsIpv6Connection || user.Ip6.Length > 0);
        if (canAccept)
        {
            return this.SendLineAsync($"DCTM {this._sid} {user.Sid} {protocol} {this.Client.TcpPort} {AdcCommand.Escape(token)}");
        }
        return this.SendLineAsync($"DRCM {this._sid} {user.Sid} {protocol} {AdcCommand.Escape(token)}");
    }

    /// <summary>
    /// Method that sends a command the hub defined. Its text holds one or more complete ADC lines. The values are escaped
    /// before they are put into the text, so a nick or a typed line cannot add a space or a line break and with it another field or line.
    /// </summary>
    public override async Task SendUserCommandAsync(UserCommand command, HubUser? user, IReadOnlyDictionary<String, String> answers)
    {
        String text = UserCommandText.Expand(command.Text, name => AdcCommand.Escape(this.GetUserCommandValue(name, user, answers)));
        foreach (String line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            await this.SendLineAsync(line).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that sends BINF when it differs from the last one sent.
    /// </summary>
    public override Task SendIdentityAsync()
    {
        if (this._sid.Length == 0)
        {
            return Task.CompletedTask;
        }
        String line;
        lock (this._infLock)
        {
            // The fields are compared without ID and PD, which only the first INF carries.
            Dictionary<String, String> fields = GetFields(this.BuildInf(false));
            if (!this._infSent)
            {
                this._infSent = true;
                this._sentFields = fields;
                line = this.BuildInf(true).ToString();
            }
            else
            {
                // An update carries only the fields that changed, and an empty value for a field that is no longer sent,
                // as the ADC specification describes. Some hubs report "Update flood detected" for repeated full INF lines.
                AdcCommand update = new()
                {
                    Type = 'B',
                    Name = "INF",
                    Sid = this._sid,
                };
                foreach (KeyValuePair<String, String> field in fields)
                {
                    String? sent = null;
                    bool isSame = this._sentFields.TryGetValue(field.Key, out sent) && sent == field.Value;
                    if (!isSame)
                    {
                        update.AddNamed(field.Key, field.Value);
                    }
                }
                foreach (String code in this._sentFields.Keys)
                {
                    if (!fields.ContainsKey(code))
                    {
                        update.AddNamed(code, String.Empty);
                    }
                }
                if (update.Parameters.Count == 0)
                {
                    return Task.CompletedTask;
                }
                this._sentFields = fields;
                line = update.ToString();
            }
        }
        return this.SendLineAsync(line);
    }

    /// <summary>
    /// Method that returns the named fields of an INF by their two-letter code.
    /// </summary>
    private static Dictionary<String, String> GetFields(AdcCommand command)
    {
        Dictionary<String, String> fields = [];
        foreach (String parameter in command.Parameters)
        {
            if (parameter.Length >= 2)
            {
                fields[parameter.Substring(0, 2)] = parameter.Substring(2);
            }
        }
        return fields;
    }

    /// <summary>
    /// Method that starts the login with HSUP.
    /// </summary>
    protected override Task OnConnectedAsync(CancellationToken cancellationToken)
    {
        // ZLIF tells the hub that it may send a group of lines as one zlib stream after the command ZON.
        String compression = this.Client.AllowHubCompression ? " ADZLIF" : String.Empty;
        // BLO0 tells the hub that it may ask for a bloom filter over the hashes of the shared files.
        String bloom = this.Client.SendBloomFilter ? " ADBLO0" : String.Empty;
        // UCM0 tells the hub that it may define menu entries.
        String userCommands = this.Client.AllowHubUserCommands ? " ADUCM0" : String.Empty;
        // PFSR tells the hub that this client sends and reads PSR, the command of partial file sharing.
        String partial = this.Client.SharePartialFiles ? " ADPFSR" : String.Empty;
        // DHT0 tells the hub that this client takes part in the DHT.
        String dht = this.Client.UsesDht ? " ADDHT0" : String.Empty;
        return this.SendLineAsync($"HSUP ADBASE ADTIGR{compression}{bloom}{userCommands}{partial}{dht}");
    }

    /// <summary>
    /// Method that clears the session state before a new connection.
    /// </summary>
    protected override void ResetSession()
    {
        base.ResetSession();
        this._sid = String.Empty;
        lock (this._infLock)
        {
            this._infSent = false;
            this._sentFields = [];
        }
        this._passwordSalt = null;
    }

    /// <summary>
    /// Method that dispatches one hub line to its handler.
    /// </summary>
    protected override async Task HandleLineAsync(Byte[] line, CancellationToken cancellationToken)
    {
        String text = Encoding.UTF8.GetString(line);
        this.LogTraffic("<<", text);
        AdcCommand? command = AdcCommand.Parse(text);
        if (command == null)
        {
            return;
        }
        switch (command.Name)
        {
            case "SID":
                await this.HandleSidAsync(command).ConfigureAwait(false);
                break;
            case "INF":
                this.HandleInf(command);
                break;
            case "QUI":
                await this.HandleQuitAsync(command).ConfigureAwait(false);
                break;
            case "MSG":
                this.HandleMessage(command);
                break;
            case "STA":
                this.HandleStatus(command);
                break;
            case "GPA":
                await this.HandlePasswordRequestAsync(command).ConfigureAwait(false);
                break;
            case "SCH":
                this.HandleSearch(command);
                break;
            case "RES":
                this.HandleResult(command);
                break;
            case "PSR":
                this.HandlePartialResult(command);
                break;
            case "CTM":
                this.HandleConnectToMe(command);
                break;
            case "RCM":
                await this.HandleRevConnectToMeAsync(command).ConfigureAwait(false);
                break;
            case "CMD":
                this.HandleUserCommand(command);
                break;
            case "GET":
                await this.HandleGetAsync(command).ConfigureAwait(false);
                break;
            case "ZON":
                this.StartCompressedInput();
                break;
            case "NAT":
                await this.HandleNatTraversalAsync(command, false).ConfigureAwait(false);
                break;
            case "RNT":
                await this.HandleNatTraversalAsync(command, true).ConfigureAwait(false);
                break;
        }
    }

    /// <summary>
    /// Method that stores the SID the hub assigned and sends the first BINF.
    /// </summary>
    private async Task HandleSidAsync(AdcCommand command)
    {
        if (command.Parameters.Count == 0)
        {
            return;
        }
        this._sid = command.Parameters[0];
        await this.SendIdentityAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Method that stores hub info from IINF and user info from BINF.
    /// </summary>
    private void HandleInf(AdcCommand command)
    {
        if (command.Type == 'I')
        {
            String? hubName = command.GetNamed("NI");
            if (hubName != null)
            {
                this.SetHubName(hubName);
            }
            String? description = command.GetNamed("DE");
            if (description != null)
            {
                this.SetTopic(description);
            }
            return;
        }
        if (command.Type != 'B')
        {
            return;
        }
        HubUser user = this.GetUser(command.Sid) ?? new HubUser { Key = command.Sid, Sid = command.Sid, };
        ApplyInfFields(command, user);
        user.IsActive = this.AcceptsConnectionsFromHere(user);
        bool isSelf = command.Sid == this._sid;
        user.IsSelf = isSelf;
        this.UpdateUser(user);
        if (!isSelf)
        {
            return;
        }
        this.OwnIp = user.Ip.Length > 0 ? user.Ip : this.OwnIp;
        this.IsOperator = user.IsOperator;
        if (this.State != HubState.Connected)
        {
            this.SetState(HubState.Connected);
            this.AddStatus("Logged in.", ChatStatusKind.Connection);
        }
    }

    /// <summary>
    /// Method that removes a user that left, or handles a kick or redirect of the local user.
    /// </summary>
    private async Task HandleQuitAsync(AdcCommand command)
    {
        if (command.Parameters.Count == 0)
        {
            return;
        }
        String sid = command.Parameters[0];
        if (sid != this._sid)
        {
            this.RemoveUser(sid);
            return;
        }
        String reason = command.GetNamed("MS") ?? String.Empty;
        this.AddStatus(reason.Length > 0 ? $"The hub closed the connection: {reason}" : "The hub closed the connection.", ChatStatusKind.HubMessage);
        String? redirect = command.GetNamed("RD");
        if (redirect != null && redirect.Length > 0)
        {
            await this.RedirectAsync(redirect).ConfigureAwait(false);
            return;
        }
        bool isPermanent = command.GetNamed("TL") == "-1";
        if (isPermanent)
        {
            this.StopReconnecting();
        }
    }

    /// <summary>
    /// Method that raises chat or private message events for MSG commands.
    /// </summary>
    private void HandleMessage(AdcCommand command)
    {
        if (command.Parameters.Count == 0)
        {
            return;
        }
        String text = command.Parameters[0];
        if (command.Type == 'I')
        {
            this.AddStatus(text, ChatStatusKind.HubMessage);
            return;
        }
        HubUser? sender = this.GetUser(command.Sid);
        bool isAction = command.GetNamed("ME") == "1";
        ChatMessage message = new()
        {
            Nick = sender?.Nick ?? command.Sid,
            Text = text,
            Kind = isAction ? ChatMessageKind.Action : ChatMessageKind.Chat,
            IsSelf = command.Sid == this._sid,
            IsFromOperator = sender?.IsOperator ?? false,
        };
        String? privateGroup = command.GetNamed("PM");
        if (privateGroup == null)
        {
            this.RaiseChat(message);
            return;
        }

        // The hub echoes private messages back to the sender. The UI adds them when they are sent, so echoes are dropped.
        if (message.IsSelf || sender == null)
        {
            return;
        }
        this.RaisePrivate(sender, message);
    }

    /// <summary>
    /// Method that shows STA messages from the hub and stops reconnecting after fatal login errors.
    /// </summary>
    private void HandleStatus(AdcCommand command)
    {
        if (command.Type != 'I' || command.Parameters.Count < 2)
        {
            return;
        }
        String code = command.Parameters[0];
        String description = command.Parameters[1];
        if (code == "000" && description.Length == 0)
        {
            return;
        }
        this.AddStatus(description, ChatStatusKind.HubMessage);
        bool isFatal = code.StartsWith('2');
        if (!isFatal)
        {
            return;
        }
        // Taken nick, bad password and permanent bans do not change on a reconnect.
        bool isPermanent = code == "221" || code == "222" || code == "223" || code == "231";
        if (isPermanent)
        {
            this.StopReconnecting();
        }
    }

    /// <summary>
    /// Method that answers GPA with the stored password, or asks the UI for one.
    /// </summary>
    private async Task HandlePasswordRequestAsync(AdcCommand command)
    {
        if (command.Parameters.Count == 0)
        {
            return;
        }
        this._passwordSalt = command.Parameters[0];
        if (this._password.Length == 0)
        {
            this.RaisePasswordRequested();
            return;
        }
        await this.SendPasswordAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Method that raises SearchRequested for searches from other users that this client can answer.
    /// </summary>
    private void HandleSearch(AdcCommand command)
    {
        if (command.Sid == this._sid)
        {
            return;
        }
        HubUser? requester = this.GetUser(command.Sid);
        if (requester == null)
        {
            return;
        }
        (String Host, Int32 Port) reply = this.GetUdpAddress(requester);
        bool canUseUdp = requester.IsActive && reply.Port > 0 && reply.Host.Length > 0;
        // Two passive users can connect to each other only through NAT traversal, so a search is answered only when both support it.
        if (!canUseUdp && !this.IsActiveMode && !this.CanAnswerPassiveSearch(requester))
        {
            return;
        }
        SearchQuery query = new()
        {
            Terms = command.GetAllNamed("AN"),
            ExcludedTerms = command.GetAllNamed("NO"),
            Extensions = command.GetAllNamed("EX"),
            Token = command.GetNamed("TO") ?? String.Empty,
            Tth = command.GetNamed("TR"),
        };
        query.FileType = query.Tth != null ? SearchFileType.Tth : SearchFileTypes.FromExtensions(query.Extensions);
        bool isDirectorySearch = command.GetNamed("TY") == "2";
        if (isDirectorySearch)
        {
            query.FileType = SearchFileType.Directory;
        }
        ReadSizeLimits(command, query);
        ReadExtendedFields(command, query);
        IncomingSearch search = new()
        {
            Hub = this,
            Query = query,
            IsPassive = !canUseUdp,
            RequesterSid = command.Sid,
            RequesterNick = requester.Nick,
            ReplyHost = reply.Host,
            ReplyPort = reply.Port,
        };
        this.RaiseSearchRequested(search);
    }

    /// <summary>
    /// Method that raises SearchResultReceived for a DRES the hub forwarded.
    /// </summary>
    private void HandleResult(AdcCommand command)
    {
        HubUser? user = this.GetUser(command.Sid);
        SearchResult result = ParseResult(command, user);
        result.Hub = this;
        this.RaiseSearchResult(result);
    }

    /// <summary>
    /// Method that raises PeerConnectionRequested for "DCTM sid us protocol port token".
    /// </summary>
    private void HandleConnectToMe(AdcCommand command)
    {
        if (command.Parameters.Count < 3)
        {
            return;
        }
        HubUser? user = this.GetUser(command.Sid);
        if (user == null || this.GetPeerAddress(user).Length == 0)
        {
            return;
        }
        Int32 port = 0;
        bool status = Int32.TryParse(command.Parameters[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out port);
        if (!status)
        {
            return;
        }
        PeerConnectionRequest request = new()
        {
            Hub = this,
            Host = this.GetPeerAddress(user),
            Port = port,
            Token = command.Parameters[2],
            User = user,
            UseTls = command.Parameters[0] == SecurePeerProtocol,
        };
        this.RaisePeerConnectionRequested(request);
    }

    /// <summary>
    /// Method that answers "DRCM sid us protocol token" with a CTM when the local user is active.
    /// </summary>
    private async Task HandleRevConnectToMeAsync(AdcCommand command)
    {
        if (command.Parameters.Count < 2)
        {
            return;
        }
        if (!this.IsActiveMode)
        {
            await this.OfferNatTraversalAsync(command).ConfigureAwait(false);
            return;
        }
        String protocol = command.Parameters[0];
        bool isSupported = protocol == PeerProtocol || (protocol == SecurePeerProtocol && this.Client.TlsIdentity != null);
        if (!isSupported)
        {
            return;
        }

        // Plain and encrypted connections are accepted on the same port, so the answer names the protocol the other client asked for.
        String token = AdcCommand.Escape(command.Parameters[1]);
        await this.SendLineAsync($"DCTM {this._sid} {command.Sid} {protocol} {this.Client.TcpPort} {token}").ConfigureAwait(false);
    }

    /// <summary>
    /// Method that returns the address to connect to for a user: the IPv6 address when the hub connection uses IPv6
    /// and the user has one, otherwise the IPv4 address, and the IPv6 address when it is the only one.
    /// </summary>
    private String GetPeerAddress(HubUser user)
    {
        bool useIpv6 = this.IsIpv6Connection && user.Ip6.Length > 0;
        if (useIpv6)
        {
            return user.Ip6;
        }
        return user.KnownAddress;
    }

    /// <summary>
    /// Method that tells whether this client can open a connection to the user: the user must accept connections in the address family
    /// of the address GetPeerAddress picks. A user with TCP6 only is passive for this client when the hub is reached over IPv4,
    /// since the hub then sends no IPv6 address; such a user answers a connection request with NAT traversal or not at all.
    /// </summary>
    private bool AcceptsConnectionsFromHere(HubUser user)
    {
        bool usesIpv6 = this.IsIpv6Connection ? user.Ip6.Length > 0 : user.Ip.Length == 0 && user.Ip6.Length > 0;
        return usesIpv6 ? user.AcceptsTcp6 : user.AcceptsTcp4;
    }

    /// <summary>
    /// Method that returns the address and the UDP port search results for a user are sent to, chosen by the same rule
    /// as the address for connections. The port is 0 when the user announced none.
    /// </summary>
    private (String Host, Int32 Port) GetUdpAddress(HubUser user)
    {
        bool hasIpv6 = user.Ip6.Length > 0 && user.UdpPort6 > 0;
        bool hasIpv4 = user.Ip.Length > 0 && user.UdpPort > 0;
        bool useIpv6 = hasIpv6 && (this.IsIpv6Connection || !hasIpv4);
        return useIpv6 ? (user.Ip6, user.UdpPort6) : (user.Ip, user.UdpPort);
    }

    /// <summary>
    /// Method that reads "CMD name" with its fields: CT names the places as a number, TT is the text to send, RM1 removes
    /// the entry and SP1 marks a separator line, which the list of entries does not show. In the name a '/' separates the names of sub-menus.
    /// The fields are looked for after the name, because a name can start with the two letters of a field.
    /// </summary>
    private void HandleUserCommand(AdcCommand command)
    {
        if (command.Parameters.Count == 0 || !this.Client.AllowHubUserCommands)
        {
            return;
        }
        String[] titleParts = command.Parameters[0].Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        String title = String.Join(" / ", titleParts);
        Dictionary<String, String> fields = [];
        foreach (String parameter in command.Parameters.Skip(1))
        {
            if (parameter.Length >= 2)
            {
                fields[parameter.Substring(0, 2)] = parameter.Substring(2);
            }
        }
        if (fields.GetValueOrDefault("RM") == "1")
        {
            this.RemoveUserCommands(UserCommandContext.All, title);
            return;
        }
        Int32 contextValue = 0;
        bool status = Int32.TryParse(fields.GetValueOrDefault("CT") ?? String.Empty, NumberStyles.Integer, CultureInfo.InvariantCulture, out contextValue);
        String? text = fields.GetValueOrDefault("TT");
        bool isEntry = status && text != null && fields.GetValueOrDefault("SP") != "1";
        if (!isEntry)
        {
            return;
        }
        UserCommand entry = new()
        {
            Title = title,
            Text = text!,
            Contexts = (UserCommandContext)contextValue & UserCommandContext.All,
            IsOncePerUser = fields.GetValueOrDefault("CO") == "1",
        };
        this.AddUserCommand(entry);
    }

    /// <summary>
    /// Method that returns the value for a placeholder of a hub command. ADC hubs also use the session IDs and the client IDs.
    /// </summary>
    protected override String GetUserCommandValue(String name, HubUser? user, IReadOnlyDictionary<String, String> answers)
    {
        return name switch
        {
            "mySID" => this._sid,
            "userSID" => user?.Sid ?? String.Empty,
            "myCID" => this.Client.Cid,
            "userCID" => user?.Cid ?? String.Empty,
            _ => base.GetUserCommandValue(name, user, answers),
        };
    }

    /// <summary>
    /// Method that answers "GET blom / 0 bytes BKk BHh" from the hub with a bloom filter over the TTH roots of the shared files:
    /// the line "SND blom / 0 bytes" followed by that number of bytes. Values the client cannot use are answered with an error status.
    /// </summary>
    private async Task HandleGetAsync(AdcCommand command)
    {
        bool isBloomRequest = command.Parameters.Count >= 4 && command.Parameters[0] == "blom" && this.Client.SendBloomFilter;
        if (!isBloomRequest)
        {
            return;
        }
        Int64 byteCount = 0;
        Int32 hashCount = 0;
        Int32 bitsPerHash = 0;
        bool status = Int64.TryParse(command.Parameters[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out byteCount);
        status = status && Int32.TryParse(command.GetNamed("BK") ?? String.Empty, NumberStyles.Integer, CultureInfo.InvariantCulture, out hashCount);
        status = status && Int32.TryParse(command.GetNamed("BH") ?? String.Empty, NumberStyles.Integer, CultureInfo.InvariantCulture, out bitsPerHash);
        if (!status || !BloomFilter.AreValidParameters(byteCount, hashCount, bitsPerHash))
        {
            await this.SendLineAsync($"HSTA 140 {AdcCommand.Escape("Unsupported bloom filter values")}").ConfigureAwait(false);
            return;
        }
        IReadOnlyList<String> roots = this.Client.GetSharedTths();
        Byte[] filter = await Task.Run(() => BloomFilter.Build(roots.Select(Base32.Decode), (Int32)byteCount, hashCount, bitsPerHash)).ConfigureAwait(false);
        Byte[] header = _utf8.GetBytes($"HSND blom / 0 {byteCount.ToString(CultureInfo.InvariantCulture)}\n");

        // The line and the bytes go out in one write, so no other line can be sent between them.
        Byte[] message = [.. header, .. filter];
        await this.SendRawAsync(message).ConfigureAwait(false);
    }

    /// <summary>
    /// Method that answers "DRCM sid us protocol token" in passive mode. When the asking user announces NAT traversal,
    /// it gets "NAT protocol port token" with the local port of the own hub connection, which starts the traversal.
    /// </summary>
    private async Task OfferNatTraversalAsync(AdcCommand command)
    {
        HubUser? user = this.GetUser(command.Sid);
        String protocol = command.Parameters[0];
        bool isSupported = protocol == PeerProtocol || (protocol == SecurePeerProtocol && this.Client.TlsIdentity != null);
        bool canTraverse = this.Client.AllowNatTraversal && isSupported && user != null && user.SupportsNatTraversal && this.LocalPort > 0;
        if (!canTraverse)
        {
            return;
        }
        String token = AdcCommand.Escape(command.Parameters[1]);
        await this.SendLineAsync($"DNAT {this._sid} {command.Sid} {protocol} {this.LocalPort} {token}").ConfigureAwait(false);
    }

    /// <summary>
    /// Method that handles "NAT protocol port token" and its answer "RNT protocol port token". Both make this client open
    /// a connection to the other user from the local port of the hub connection. The side that received NAT answers with RNT
    /// and starts the protocol handshake on the new connection, the side that received RNT waits for it.
    /// </summary>
    private async Task HandleNatTraversalAsync(AdcCommand command, bool isAnswer)
    {
        if (command.Parameters.Count < 3 || !this.Client.AllowNatTraversal || this.LocalPort == 0)
        {
            return;
        }
        HubUser? user = this.GetUser(command.Sid);
        if (user == null || this.GetPeerAddress(user).Length == 0)
        {
            return;
        }
        String protocol = command.Parameters[0];
        bool isSupported = protocol == PeerProtocol || (protocol == SecurePeerProtocol && this.Client.TlsIdentity != null);
        Int32 port = 0;
        bool status = Int32.TryParse(command.Parameters[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out port);
        if (!isSupported || !status)
        {
            return;
        }
        PeerConnectionRequest request = new()
        {
            Hub = this,
            Host = this.GetPeerAddress(user),
            Port = port,
            Token = command.Parameters[2],
            User = user,
            UseTls = protocol == SecurePeerProtocol,
            LocalPort = this.LocalPort,
            AcceptsHandshake = isAnswer,
        };
        this.RaisePeerConnectionRequested(request);
        if (!isAnswer)
        {
            await this.SendLineAsync($"DRNT {this._sid} {command.Sid} {protocol} {this.LocalPort} {AdcCommand.Escape(command.Parameters[2])}").ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that sends HPAS with the Tiger hash of the password and the salt from GPA.
    /// </summary>
    private Task SendPasswordAsync()
    {
        if (this._passwordSalt == null)
        {
            return Task.CompletedTask;
        }
        Byte[] passwordBytes = Encoding.UTF8.GetBytes(this._password);
        Byte[] salt = Base32.Decode(this._passwordSalt);
        Byte[] data = [.. passwordBytes, .. salt];
        String hash = Base32.Encode(TigerHash.Compute(data));
        this.IsRegistered = true;
        return this.SendLineAsync($"HPAS {hash}");
    }

    /// <summary>
    /// Method that builds the BINF of the local user. The client ID and the private ID are only sent in the first INF of a login.
    /// A hub identifies the client by them once. Hub software such as ADCH++ closes the connection with "CID changes not allowed"
    /// when a later INF names the client ID again, also when the value is the same.
    /// </summary>
    private AdcCommand BuildInf(bool isFirst)
    {
        (Int32 Normal, Int32 Registered, Int32 Operator) counts = this.Client.GetHubCounts();
        String description = this.Options.Description.Length > 0 ? this.Options.Description : this.Client.Description;
        AdcCommand command = new()
        {
            Type = 'B',
            Name = "INF",
            Sid = this._sid,
        };
        if (isFirst)
        {
            command.AddNamed("ID", this.Client.Cid);
            command.AddNamed("PD", this.Client.Pid);
        }
        command.AddNamed("NI", this.OwnNick);
        command.AddNamed("DE", this.Client.FormatDescription(description));
        command.AddNamed("EM", this.Client.Email);
        command.AddNamed("SL", this.Client.UploadSlots.ToString(CultureInfo.InvariantCulture));
        command.AddNamed("FS", this.Client.FreeSlots.ToString(CultureInfo.InvariantCulture));
        command.AddNamed("SS", this.Client.ShareSize.ToString(CultureInfo.InvariantCulture));
        command.AddNamed("SF", this.Client.SharedFiles.ToString(CultureInfo.InvariantCulture));
        if (!this.Client.UseMinimalTag)
        {
            command.AddNamed("HN", counts.Normal.ToString(CultureInfo.InvariantCulture));
            command.AddNamed("HR", counts.Registered.ToString(CultureInfo.InvariantCulture));
            command.AddNamed("HO", counts.Operator.ToString(CultureInfo.InvariantCulture));
        }
        command.AddNamed("AP", this.Client.ClientName);
        command.AddNamed("VE", this.Client.ClientVersion);
        // ADC0 tells other clients that this client accepts encrypted connections, KP is the keyprint of its certificate.
        TlsIdentity? identity = this.Client.TlsIdentity;
        if (identity != null)
        {
            command.AddNamed("KP", identity.Keyprint);
        }
        // ASCH in the SU field tells that this client reads the extra search fields GR, RX, MT, OT and NT.
        // The hub replaces the address 0.0.0.0 or :: with the address it sees the client at. It does this for the
        // address family of the hub connection, so the fields of that family are sent: I4, U4, TCP4, UDP4 or I6, U6, TCP6, UDP6.
        // The address field is sent in passive mode too. The hub software Luadch before version 3 refuses an INF without I4 or I6
        // with "No CID/PID/NICK/IP found in your INF." and asks the client never to reconnect. DC++ also always sends it.
        bool isIpv6 = this.IsIpv6Connection;
        String family = isIpv6 ? "6" : "4";
        String anyAddress = isIpv6 ? "::" : "0.0.0.0";
        command.AddNamed($"I{family}", anyAddress);
        List<String> features = ["ASCH"];
        if (identity != null)
        {
            features.Add("ADC0");
            if (this.Client.AllowPeerChat)
            {
                // CCPM tells other clients that private messages can go over a direct encrypted connection.
                features.Add("CCPM");
            }
        }
        if (!this.IsActiveMode)
        {
            if (this.Client.AllowNatTraversal)
            {
                // NAT0 announces NAT traversal, for which the other side uses the address the hub filled in.
                features.Add("NAT0");
            }
            command.AddNamed("SU", String.Join(',', features));
            return command;
        }
        features.Add($"TCP{family}");
        features.Add($"UDP{family}");
        command.AddNamed("SU", String.Join(',', features));
        command.AddNamed($"U{family}", this.Client.UdpPort.ToString(CultureInfo.InvariantCulture));
        return command;
    }

    /// <summary>
    /// Method that copies the INF fields present in the command into the user. An empty value clears the field.
    /// </summary>
    private static void ApplyInfFields(AdcCommand command, HubUser user)
    {
        foreach (String parameter in command.Parameters)
        {
            if (parameter.Length < 2)
            {
                continue;
            }
            String code = parameter.Substring(0, 2);
            String value = parameter.Substring(2);
            ApplyInfField(code, value, user);
        }
        String? application = command.GetNamed("AP");
        String? version = command.GetNamed("VE");
        if (application != null && version != null)
        {
            // DC++ writes its name as "++".
            user.Client = $"{(application == "++" ? "DC++" : application)} {version}";
        }
    }

    /// <summary>
    /// Method that copies one INF field into the user.
    /// </summary>
    private static void ApplyInfField(String code, String value, HubUser user)
    {
        switch (code)
        {
            case "ID":
                user.Cid = value;
                break;
            case "NI":
                user.Nick = value;
                break;
            case "DE":
                user.Description = value;
                break;
            case "EM":
                user.Email = value;
                break;
            case "VE":
                user.Client = value;
                break;
            case "SS":
                user.ShareSize = ParseInt64(value);
                break;
            case "SF":
                user.SharedFiles = (Int32)ParseInt64(value);
                break;
            case "SL":
                user.Slots = (Int32)ParseInt64(value);
                break;
            case "FS":
                user.FreeSlots = (Int32)ParseInt64(value);
                break;
            case "I4":
                user.Ip = value;
                break;
            case "U4":
                user.UdpPort = (Int32)ParseInt64(value);
                break;
            case "I6":
                user.Ip6 = value;
                break;
            case "U6":
                user.UdpPort6 = (Int32)ParseInt64(value);
                break;
            case "SU":
                user.AcceptsTcp4 = value.Contains("TCP4", StringComparison.Ordinal);
                user.AcceptsTcp6 = value.Contains("TCP6", StringComparison.Ordinal);
                user.IsModeKnown = true;
                user.SupportsTls = value.Contains("ADC0", StringComparison.Ordinal) || value.Contains("ADCS", StringComparison.Ordinal);
                user.SupportsNatTraversal = value.Contains("NAT0", StringComparison.Ordinal);
                user.SupportsPeerChat = value.Contains("CCPM", StringComparison.Ordinal);
                break;
            case "KP":
                user.Keyprint = value;
                break;
            case "AW":
                user.IsAway = value.Length > 0 && value != "0";
                break;
            case "CT":
                Int64 type = ParseInt64(value);
                user.IsBot = (type & 1) != 0;
                user.IsOperator = (type & (4 | 8 | 16)) != 0;
                break;
        }
    }

    /// <summary>
    /// Method that reads the search fields of the extension ASCH. GR names file type groups as a sum of 1 audio, 2 compressed,
    /// 4 document, 8 executable, 16 picture and 32 video. RX lists extensions to leave out. MT tells where the terms must match:
    /// 0 in the path, 1 in the name, 2 the whole name. OT and NT limit the modification time, in seconds since 1970.
    /// </summary>
    internal static void ReadExtendedFields(AdcCommand command, SearchQuery query)
    {
        Int32 groups = 0;
        bool status = Int32.TryParse(command.GetNamed("GR") ?? String.Empty, NumberStyles.Integer, CultureInfo.InvariantCulture, out groups);
        if (status && query.Extensions.Count == 0)
        {
            for (Int32 index = 0; index < _groupTypes.Length; index++)
            {
                bool isNamed = (groups & (1 << index)) != 0;
                if (isNamed)
                {
                    query.Extensions.AddRange(SearchFileTypes.GetExtensions(_groupTypes[index]));
                }
            }
            bool keepsType = query.FileType == SearchFileType.Tth || query.FileType == SearchFileType.Directory;
            if (!keepsType)
            {
                query.FileType = SearchFileTypes.FromExtensions(query.Extensions);
            }
        }
        query.ExcludedExtensions = command.GetAllNamed("RX");
        query.MatchType = command.GetNamed("MT") switch
        {
            "1" => SearchMatchType.Name,
            "2" => SearchMatchType.ExactName,
            _ => SearchMatchType.Path,
        };
        query.ModifiedBefore = ReadTime(command.GetNamed("OT"));
        query.ModifiedAfter = ReadTime(command.GetNamed("NT"));
    }

    /// <summary>
    /// Method that reads a time given in seconds since 1970. It returns null when the text is missing or not a time.
    /// </summary>
    private static DateTime? ReadTime(String? text)
    {
        Int64 seconds = 0;
        bool status = Int64.TryParse(text ?? String.Empty, NumberStyles.Integer, CultureInfo.InvariantCulture, out seconds);
        if (!status || seconds < 0 || seconds > 253402300799)
        {
            return null;
        }
        return DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
    }

    /// <summary>
    /// Method that reads the GE, LE and EQ size limits of a search.
    /// </summary>
    private static void ReadSizeLimits(AdcCommand command, SearchQuery query)
    {
        String? minimum = command.GetNamed("GE");
        String? maximum = command.GetNamed("LE");
        String? exact = command.GetNamed("EQ");
        if (minimum != null)
        {
            query.MinSize = ParseInt64(minimum);
        }
        if (maximum != null)
        {
            query.MaxSize = ParseInt64(maximum);
        }
        if (exact == null)
        {
            return;
        }
        query.MinSize = ParseInt64(exact);
        query.MaxSize = query.MinSize;
    }

    /// <summary>
    /// Method that parses a number and returns zero for invalid text.
    /// </summary>
    private static Int64 ParseInt64(String text)
    {
        Int64 value = 0;
        Int64.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        return value;
    }

    /// <summary>
    /// Text encoding of ADC, which is always UTF-8.
    /// </summary>
    public override Encoding Encoding => _utf8;

    /// <summary>
    /// Whether the client is in active mode on this hub. On a hub reached over IPv6 this needs active mode set by hand,
    /// because a port the router opened with NAT-PMP or UPnP leads to the IPv4 address only.
    /// </summary>
    private bool IsActiveMode => this.IsIpv6Connection ? this.Client.AcceptsIpv6Connections : this.Client.Mode == ConnectionMode.Active;

    private static readonly Encoding _utf8 = new UTF8Encoding(false);
    private static readonly SearchFileType[] _groupTypes = [SearchFileType.Audio, SearchFileType.Compressed, SearchFileType.Document, SearchFileType.Executable, SearchFileType.Picture, SearchFileType.Video];
    private String _sid = String.Empty;
    private String _password;
    private String? _passwordSalt;
    private readonly Lock _infLock = new();
    private bool _infSent;
    private Dictionary<String, String> _sentFields = [];
}
