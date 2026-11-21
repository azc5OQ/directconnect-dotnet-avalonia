using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Hubs.Adc;
using DcAvalonia.Core.Net;
using DcAvalonia.Core.Search;
using DcAvalonia.Core.Settings;
using DcAvalonia.Core.Share;

namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that runs the DHT of StrongDC++ and its successors: a network of clients without a hub. Each client keeps a table of other
/// clients (nodes) and stores which users have files whose TTH is close to its own client ID. A client publishes its files to the
/// nodes closest to each TTH (command PUB), and a search for a TTH asks nodes closer and closer to it until one answers with the users
/// who have the file. Connections for transfers are requested over UDP (CTM, RCM) and then run as ADC peer connections.
/// For the transfer code the DHT is a hub with the address "DHT", whose users are the known nodes.
/// </summary>
public sealed class DhtNetwork : IHub, IAsyncDisposable
{
    /// <summary>
    /// Constructor that stores the client data, the data folder for dht.json and the options.
    /// </summary>
    public DhtNetwork(IClientContext client, String dataDirectory, DhtOptions options)
    {
        this._client = client;
        this._options = options;
        this._store = new DhtStore(dataDirectory);
        this._ownCid = Base32.Decode(client.Cid);
        this._table = new DhtRoutingTable(this._ownCid);
        this._http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20),
        };
        this._http.DefaultRequestHeaders.UserAgent.ParseAdd($"{DcClient.ApplicationTag}/{DcClient.ApplicationVersion}");
    }

    /// <summary>
    /// Method that opens the UDP port, loads the saved nodes, contacts the given nodes ("address:port") and, when no node is known,
    /// asks the bootstrap address for a list. dhtKey is the random key the UDP keys of this client are made from.
    /// </summary>
    public async Task StartAsync(Int32 port, Byte[] dhtKey, String bootstrapUrl, IEnumerable<String> manualNodes)
    {
        if (this._socket != null)
        {
            return;
        }
        this._dhtKey = dhtKey;
        this._startedAt = DateTime.Now;
        this._firewall.Restart();
        DhtSocket socket = new();
        socket.PacketReceived += this.OnPacketReceived;
        socket.Start(port);
        this._socket = socket;
        this.Port = socket.Port;
        AppLog.Info($"DHT: started on UDP port {this.Port}");
        this._timer = new Timer(this.OnTimer, null, this._options.TickInterval, this._options.TickInterval);
        this.StateChanged?.Invoke(this, EventArgs.Empty);
        this.StatusChanged?.Invoke(this, EventArgs.Empty);
        foreach (DhtListEntry saved in this._store.Load())
        {
            DhtNode? node = this.AddKnownNode(saved, 2);
            if (node != null)
            {
                this.SendInfo(node, InfPing);
            }
        }
        foreach (String text in manualNodes)
        {
            this.AddNode(text);
        }
        if (this._table.Count == 0 && bootstrapUrl.Length > 0)
        {
            await this.LoadBootstrapListAsync(bootstrapUrl).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that saves the nodes and closes the UDP port.
    /// </summary>
    public async Task StopAsync()
    {
        DhtSocket? socket = this._socket;
        if (socket == null)
        {
            return;
        }
        this._timer?.Dispose();
        this._timer = null;
        this.SaveNodes();
        socket.PacketReceived -= this.OnPacketReceived;
        await socket.DisposeAsync().ConfigureAwait(false);
        this._socket = null;
        lock (this._sync)
        {
            this._searches.Clear();
            this._pendingConnections.Clear();
        }
        AppLog.Info("DHT: stopped");
        this.StateChanged?.Invoke(this, EventArgs.Empty);
        this.StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that stops the DHT.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await this.StopAsync().ConfigureAwait(false);
        this._http.Dispose();
    }

    /// <summary>
    /// Method that contacts a node given as "address:port" by hand. Its client ID is not known yet, so the first packet is not encrypted.
    /// When it answers, it is asked for its list of nodes. It returns false when the text is not an IPv4 address and a port.
    /// </summary>
    public bool AddNode(String text)
    {
        (String Ip, Int32 Port)? endPoint = ParseEndPoint(text);
        if (endPoint == null || this._socket == null)
        {
            return false;
        }
        lock (this._sync)
        {
            this._bootstrapAddresses.Add($"{endPoint.Value.Ip}:{endPoint.Value.Port}");
        }
        AppLog.Info($"DHT: contacting {endPoint.Value.Ip}:{endPoint.Value.Port}");
        this.SendInfo(endPoint.Value.Ip, endPoint.Value.Port, InfPing, null, null);
        return true;
    }

    /// <summary>
    /// Method that reads "address:port" with an IPv4 address and a port from 1 to 65535.
    /// </summary>
    public static (String Ip, Int32 Port)? ParseEndPoint(String text)
    {
        String trimmed = text.Trim();
        Int32 colon = trimmed.LastIndexOf(':');
        if (colon <= 0)
        {
            return null;
        }
        IPAddress? address = null;
        Int32 port = 0;
        bool isValid = IPAddress.TryParse(trimmed.Substring(0, colon), out address)
            && address.AddressFamily == AddressFamily.InterNetwork
            && Int32.TryParse(trimmed.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out port)
            && port > 0 && port <= 65535;
        return isValid ? (address!.ToString(), port) : null;
    }

    /// <summary>
    /// Method that starts a search for the users who have a file. Sources this client stores itself are reported at once, which a
    /// network of two clients needs, since the file is published to the only other node. queryToken ties the results to a search of the
    /// user; it is empty for searches of the download queue.
    /// </summary>
    public void SearchFile(String tth, String queryToken)
    {
        if (this._socket == null || !Base32.IsValid(tth, TigerHash.HashSize))
        {
            return;
        }
        DhtSearch search = new(tth, DhtSearchType.File, CreateToken(), DhtOptions.FileSearchLifetime)
        {
            QueryToken = queryToken,
        };
        foreach (DhtListEntry source in this._index.Find(tth))
        {
            this.ReportSource(search, source);
        }
        this.StartSearch(search);
    }


    /// <summary>
    /// Method that does nothing: the DHT starts with StartAsync.
    /// </summary>
    public Task ConnectAsync() => Task.CompletedTask;

    /// <summary>
    /// Method that stops the DHT.
    /// </summary>
    public Task DisconnectAsync() => this.StopAsync();

    /// <summary>
    /// Method that does nothing: the DHT has no main chat.
    /// </summary>
    public Task SendChatAsync(String text) => Task.CompletedTask;

    /// <summary>
    /// Method that does nothing: private messages are not sent over the DHT.
    /// </summary>
    public Task SendPrivateAsync(HubUser user, String text) => Task.CompletedTask;

    /// <summary>
    /// Method that does nothing: the DHT has no password.
    /// </summary>
    public Task SubmitPasswordAsync(String password) => Task.CompletedTask;

    /// <summary>
    /// Method that searches the DHT for a TTH. Searches by name are not possible in the DHT and are ignored.
    /// </summary>
    public Task SendSearchAsync(SearchQuery query)
    {
        if (query.Tth != null)
        {
            this.SearchFile(query.Tth, query.Token);
        }
        return Task.CompletedTask;
    }

    /// <summary>
    /// Method that does nothing: DHT nodes do not send searches by name.
    /// </summary>
    public Task SendSearchResultsAsync(IncomingSearch search, IReadOnlyList<ShareMatch> matches) => Task.CompletedTask;

    /// <summary>
    /// Method that sends PSR over the DHT to a node: the blocks this client has, and with wantsReply the request for the blocks of the node.
    /// </summary>
    public Task SendPartialResultAsync(HubUser? user, String replyHost, Int32 replyPort, String tth, IReadOnlyList<(Int32 Start, Int32 End)> blocks, bool wantsReply)
    {
        DhtNode? node = user == null ? null : this.FindNode(user.Cid);
        if (node == null)
        {
            return Task.CompletedTask;
        }
        AdcCommand command = new()
        {
            Type = 'U',
            Name = "PSR",
        };
        command.AddNamed("U4", (wantsReply ? this.Port : 0).ToString(CultureInfo.InvariantCulture));
        command.AddNamed("TR", tth);
        command.AddNamed("PC", blocks.Count.ToString(CultureInfo.InvariantCulture));
        command.AddNamed("PI", Transfers.BlockRanges.Format(blocks));
        this.Send(command, node);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Method that asks a node for a transfer connection: CTM in active mode, so the node connects to this client, RCM in passive mode,
    /// so the node answers with CTM. Both clients first exchange INF with the flag for a connection, as StrongDC++ requires,
    /// so the request waits until the node answered that INF.
    /// </summary>
    public Task RequestPeerConnectionAsync(HubUser user, String token)
    {
        DhtNode? node = this.FindNode(user.Cid);
        if (node == null || this._socket == null)
        {
            return Task.CompletedTask;
        }
        String protocol = this._client.TlsIdentity != null && user.SupportsTls ? SecurePeerProtocol : PeerProtocol;
        if (!node.IsOnline)
        {
            lock (this._sync)
            {
                this._pendingConnections[node.Cid] = (protocol, token, DateTime.Now);
            }
            this.SendInfo(node, InfPing | InfConnection);
            return Task.CompletedTask;
        }
        this.SendConnectionRequest(node, protocol, token);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Method that does nothing: the INF of the DHT is sent with each ping.
    /// </summary>
    public Task SendIdentityAsync() => Task.CompletedTask;

    /// <summary>
    /// Method that returns no entries: the DHT defines no menu entries.
    /// </summary>
    public IReadOnlyList<UserCommand> GetUserCommands(UserCommandContext context) => [];

    /// <summary>
    /// Method that does nothing: the DHT defines no menu entries.
    /// </summary>
    public Task SendUserCommandAsync(UserCommand command, HubUser? user, IReadOnlyDictionary<String, String> answers) => Task.CompletedTask;

    /// <summary>
    /// Method that does nothing: DHT packets are always UTF-8.
    /// </summary>
    public void SetEncoding(String name)
    {
    }

    /// <summary>
    /// Method that does nothing: the address of a node is the address its packets come from.
    /// </summary>
    public void SetUserAddress(HubUser user, IPAddress address)
    {
    }

    /// <summary>
    /// Method that returns the user entries of all known nodes and sources.
    /// </summary>
    public IReadOnlyList<HubUser> GetUsers()
    {
        lock (this._sync)
        {
            return this._users.Values.Select(node => node.User).ToList();
        }
    }

    /// <summary>
    /// Method that finds a known node by the nick it sent in its INF.
    /// </summary>
    public HubUser? FindUserByNick(String nick)
    {
        lock (this._sync)
        {
            return this._users.Values.Select(node => node.User).FirstOrDefault(user => user.Nick == nick);
        }
    }

    /// <summary>
    /// Method that finds a known node by its client ID.
    /// </summary>
    public HubUser? FindUserByCid(String cid)
    {
        return this.FindNode(cid)?.User;
    }


    /// <summary>
    /// Method that reads a received packet and handles its command. Packets from private addresses, with a bad client ID, from this
    /// client itself, or beyond the flood limits are dropped. Every valid packet adds or renews its sender in the node table.
    /// </summary>
    private void OnPacketReceived(Object? sender, UdpPacketEventArgs packet)
    {
        String ip = packet.Sender.Address.MapToIPv4().ToString();
        Int32 port = packet.Sender.Port;
        if (!this.IsGoodAddress(ip, port) || this.IsOwnAddress(ip, port))
        {
            return;
        }
        Byte[] ownKey = DhtPacketCodec.ComputeUdpKey(this._dhtKey, ip);
        bool usedUdpKey = false;
        String? line = DhtPacketCodec.Decode(packet.Data, this._ownCid, ownKey, out usedUdpKey);
        if (line == null)
        {
            AppLog.Debug($"DHT: << {ip}:{port} sent {packet.Data.Length} bytes that could not be read, first byte 0x{packet.Data[0]:X2}", LogCategory.Protocol);
            return;
        }
        String way = packet.Data[0] == DhtPacketCodec.PlainHeader || packet.Data[0] == DhtPacketCodec.CompressedHeader ? "not encrypted" : usedUdpKey ? "encrypted with the own UDP key" : "encrypted with the client ID";
        AppLog.Debug($"DHT: << {ip}:{port} ({way}): {(line.Length > 400 ? line[..400] : line.TrimEnd('\n'))}", LogCategory.Protocol);
        AdcCommand? command = AdcCommand.Parse(line.TrimEnd('\n'));
        if (command == null || command.Type != 'U' || !Base32.IsValid(command.Cid, TigerHash.HashSize) || command.Cid == this._client.Cid)
        {
            return;
        }
        if (!this._flood.Allow(ip, command.Name))
        {
            AppLog.Debug($"DHT: {command.Name} from {ip} dropped, more than the limit per minute or not asked for");
            return;
        }
        DhtNode node = this.TouchNode(command.Cid, ip, port, command.GetNamed("UK"));
        String? firewallPort = command.GetNamed("FW");
        if (firewallPort != null)
        {
            this.AnswerFirewallCheck(node, firewallPort);
        }
        switch (command.Name)
        {
            case "INF":
                this.HandleInfo(node, command);
                break;
            case "SCH":
                this.HandleSearch(node, command);
                break;
            case "RES":
                this.HandleResult(node, command);
                break;
            case "PUB":
                this.HandlePublish(node, command);
                break;
            case "CTM":
                this.HandleConnectToMe(node, command);
                break;
            case "RCM":
                this.HandleRevConnectToMe(node, command);
                break;
            case "PSR":
                this.HandlePartialResult(node, command);
                break;
            case "GET":
                this.HandleGet(node, command);
                break;
            case "SND":
                this.HandleSend(node, command);
                break;
            case "STA":
                this.HandleStatus(node, command);
                break;
        }
    }

    /// <summary>
    /// Method that adds the sender of a packet to the table, or renews it: the node answered, so its type becomes 0.
    /// The UDP key in the packet is stored for the packets to the node.
    /// </summary>
    private DhtNode TouchNode(String cid, String ip, Int32 port, String? udpKey)
    {
        DhtNode? node = this.FindNode(cid);
        if (node == null)
        {
            node = new DhtNode(cid, ip, port);
            lock (this._sync)
            {
                this._users[cid] = node;
            }
        }
        node.Ip = ip;
        node.UdpPort = port;
        node.User.Ip = ip;
        node.Type = 0;
        node.LastSeen = DateTime.Now;
        if (udpKey != null && Base32.IsValid(udpKey, TigerHash.HashSize))
        {
            node.UdpKey = Base32.Decode(udpKey);
            node.UdpKeyAddress = this._firewall.ExternalIp;
        }
        bool isNew = this._table.Find(cid) == null && this._table.Add(node) != null;
        if (isNew)
        {
            this.StatusChanged?.Invoke(this, EventArgs.Empty);
        }
        return node;
    }

    /// <summary>
    /// Method that adds a node named in a list, without changing the address of a node already known, since a list can name a wrong one.
    /// </summary>
    private DhtNode? AddKnownNode(DhtListEntry entry, Int32 type)
    {
        if (entry.Cid == this._client.Cid || !this.IsGoodAddress(entry.Ip, entry.UdpPort) || this.IsOwnAddress(entry.Ip, entry.UdpPort))
        {
            return null;
        }
        DhtNode? node = this.FindNode(entry.Cid);
        if (node != null)
        {
            if (this._table.Find(node.Cid) == null)
            {
                this._table.Add(node);
            }
            return node;
        }
        node = new DhtNode(entry.Cid, entry.Ip, entry.UdpPort)
        {
            Type = type,
        };
        lock (this._sync)
        {
            this._users[node.Cid] = node;
        }
        this._table.Add(node);
        return node;
    }

    /// <summary>
    /// Method that handles INF: the description of the node. TY1 asks for the INF of this client in return, TY2 tells that the node
    /// is ready for connection requests; this client then sends the requests that waited for it.
    /// </summary>
    private void HandleInfo(DhtNode node, AdcCommand command)
    {
        Int32 type = 0;
        Int32.TryParse(command.GetNamed("TY"), NumberStyles.None, CultureInfo.InvariantCulture, out type);
        HubUser user = node.User;
        String? nick = command.GetNamed("NI");
        if (!String.IsNullOrEmpty(nick))
        {
            user.Nick = nick;
        }
        String application = command.GetNamed("AP") ?? String.Empty;
        String version = command.GetNamed("VE") ?? String.Empty;
        if (application.Length > 0 || version.Length > 0)
        {
            user.Client = $"{application} {version}".Trim();
        }
        String? features = command.GetNamed("SU");
        if (features != null)
        {
            user.AcceptsTcp4 = features.Contains("TCP4", StringComparison.Ordinal);
            user.IsActive = user.AcceptsTcp4;
            user.IsModeKnown = true;
            user.SupportsTls = features.Contains("ADC0", StringComparison.Ordinal) || features.Contains("ADCS", StringComparison.Ordinal);
        }
        Int32 slots = 0;
        if (Int32.TryParse(command.GetNamed("SL"), NumberStyles.None, CultureInfo.InvariantCulture, out slots))
        {
            user.Slots = slots;
        }
        this.UserUpdated?.Invoke(this, user);
        bool wasBootstrap;
        lock (this._sync)
        {
            wasBootstrap = this._bootstrapAddresses.Remove($"{node.Ip}:{node.UdpPort}");
        }
        if (wasBootstrap)
        {
            // A node given by hand answered. Its list of nodes fills the table.
            this.SendGetNodes(node.Ip, node.UdpPort, node.CidBytes, node.UdpKey);
        }
        if ((type & InfConnection) != 0 && !node.IsOnline)
        {
            node.IsOnline = true;
            this.SendPendingConnection(node);
        }
        if ((type & InfPing) != 0)
        {
            this.SendInfo(node, type & ~InfPing);
        }
    }

    /// <summary>
    /// Method that answers SCH. A search for a file is answered with the stored sources of the file, when there are any; otherwise, and
    /// for searches for nodes, with the nodes closest to the searched ID that answered recently. No answer is sent when there is nothing to send.
    /// </summary>
    private void HandleSearch(DhtNode node, AdcCommand command)
    {
        String? token = command.GetNamed("TO");
        String? term = command.GetNamed("TR");
        Int32 type = 0;
        bool hasType = Int32.TryParse(command.GetNamed("TY"), NumberStyles.None, CultureInfo.InvariantCulture, out type);
        if (token == null || term == null || !hasType || !Base32.IsValid(term, TigerHash.HashSize))
        {
            return;
        }
        List<DhtListEntry> sources = type == (Int32)DhtSearchType.Node ? [] : this._index.Find(term).Take(DhtOptions.MaxResultSources).ToList();
        List<DhtListEntry> nodes = [];
        if (sources.Count == 0)
        {
            Int32 count = type switch
            {
                (Int32)DhtSearchType.File => 2,
                (Int32)DhtSearchType.Node => 10,
                (Int32)DhtSearchType.Store => 4,
                _ => 0,
            };
            nodes = this._table.GetClosest(Base32.Decode(term), count, 2).Select(ToEntry).ToList();
        }
        if (sources.Count == 0 && nodes.Count == 0)
        {
            return;
        }
        AdcCommand result = new()
        {
            Type = 'U',
            Name = "RES",
        };
        result.AddNamed("TO", token);
        result.AddNamed("NX", DhtNodeListXml.Build(nodes, sources));
        this.Send(result, node);
    }

    /// <summary>
    /// Method that handles RES, the answer to a search of this client: the named nodes become candidates of the search, and the named
    /// sources are reported.
    /// </summary>
    private void HandleResult(DhtNode node, AdcCommand command)
    {
        String? token = command.GetNamed("TO");
        String? xml = command.GetNamed("NX");
        DhtSearch? search = null;
        lock (this._sync)
        {
            search = this._searches.FirstOrDefault(candidate => candidate.Token == token);
        }
        (List<DhtListEntry> Nodes, List<DhtListEntry> Sources)? list = xml == null ? null : DhtNodeListXml.Parse(xml);
        if (search == null || list == null)
        {
            return;
        }
        lock (this._sync)
        {
            search.AddResponder(node);
            foreach (DhtListEntry entry in list.Value.Nodes)
            {
                DhtNode? candidate = this.AddKnownNode(entry, 3);
                if (candidate != null)
                {
                    search.AddCandidate(candidate);
                }
            }
        }
        if (search.Type != DhtSearchType.File)
        {
            return;
        }
        foreach (DhtListEntry source in list.Value.Sources)
        {
            this.ReportSource(search, source);
        }
    }

    /// <summary>
    /// Method that stores a source another node published (PUB) and confirms it with STA.
    /// </summary>
    private void HandlePublish(DhtNode node, AdcCommand command)
    {
        String? tth = command.GetNamed("TR");
        Int64 size = 0;
        bool hasSize = Int64.TryParse(command.GetNamed("SI"), NumberStyles.None, CultureInfo.InvariantCulture, out size);
        if (tth == null || !hasSize || !Base32.IsValid(tth, TigerHash.HashSize))
        {
            return;
        }
        this._index.Add(tth, new DhtListEntry
        {
            Cid = node.Cid,
            Ip = node.Ip,
            UdpPort = node.UdpPort,
            Size = size,
            IsPartial = command.GetNamed("PF") == "1",
        });
        AdcCommand answer = CreateStatus("File published");
        answer.AddNamed("FC", "PUB");
        answer.AddNamed("TR", tth);
        this.Send(answer, node);
    }

    /// <summary>
    /// Method that handles CTM "protocol port token": the node asks this client to connect to it. A node that did not exchange INF with
    /// the flag for a connection first gets that INF, as StrongDC++ does, and asks again later.
    /// </summary>
    private void HandleConnectToMe(DhtNode node, AdcCommand command)
    {
        if (!node.IsOnline)
        {
            this.SendInfo(node, InfPing | InfConnection);
            return;
        }
        Int32 port = 0;
        bool isValid = command.Parameters.Count >= 3 && Int32.TryParse(command.Parameters[1], NumberStyles.None, CultureInfo.InvariantCulture, out port) && port > 0 && port <= 65535;
        String protocol = isValid ? command.Parameters[0] : String.Empty;
        bool isSecure = protocol == SecurePeerProtocol && this._client.TlsIdentity != null;
        if (!isValid || (!isSecure && protocol != PeerProtocol))
        {
            return;
        }
        this.PeerConnectionRequested?.Invoke(this, new PeerConnectionRequest
        {
            Hub = this,
            Host = node.Ip,
            Port = port,
            Token = command.Parameters[2],
            User = node.User,
            UseTls = isSecure,
        });
    }

    /// <summary>
    /// Method that handles RCM "protocol token": a passive node asks this client for CTM. Only an active client can answer it.
    /// </summary>
    private void HandleRevConnectToMe(DhtNode node, AdcCommand command)
    {
        if (!node.IsOnline)
        {
            this.SendInfo(node, InfPing | InfConnection);
            return;
        }
        if (command.Parameters.Count < 2 || this._client.Mode != ConnectionMode.Active)
        {
            return;
        }
        String protocol = command.Parameters[0] == SecurePeerProtocol && this._client.TlsIdentity != null ? SecurePeerProtocol : PeerProtocol;
        this.SendConnectionRequest(node, protocol, command.Parameters[1]);
    }

    /// <summary>
    /// Method that handles PSR over the DHT, the blocks another user has of a file it is downloading.
    /// </summary>
    private void HandlePartialResult(DhtNode node, AdcCommand command)
    {
        (String Tth, List<(Int32 Start, Int32 End)> Blocks, Int32 ReplyPort)? fields = AdcHub.ReadPartialFields(command);
        if (fields == null)
        {
            return;
        }
        this.PartialResultReceived?.Invoke(this, new PartialSearchResult
        {
            Hub = this,
            User = node.User,
            Tth = fields.Value.Tth,
            Blocks = fields.Value.Blocks,
            ReplyPort = fields.Value.ReplyPort,
        });
    }

    /// <summary>
    /// Method that answers "GET nodes dht.xml" with up to 20 nodes that answered recently.
    /// </summary>
    private void HandleGet(DhtNode node, AdcCommand command)
    {
        if (command.Parameters.Count < 2 || command.Parameters[0] != "nodes" || command.Parameters[1] != "dht.xml")
        {
            return;
        }
        List<DhtListEntry> nodes = this._table.GetClosest(RandomNumberGenerator.GetBytes(TigerHash.HashSize), 20, 2).Select(ToEntry).ToList();
        AdcCommand answer = new()
        {
            Type = 'U',
            Name = "SND",
        };
        answer.Parameters.Add("nodes");
        answer.Parameters.Add("dht.xml");
        answer.Parameters.Add(DhtNodeListXml.Build(nodes, []));
        this.Send(answer, node);
    }

    /// <summary>
    /// Method that handles "SND nodes dht.xml list", the answer to GET: up to 20 nodes of the list are added to the table, and a search
    /// for the own client ID starts, which finds the nodes that belong into the table.
    /// </summary>
    private void HandleSend(DhtNode node, AdcCommand command)
    {
        if (command.Parameters.Count < 3 || command.Parameters[0] != "nodes" || command.Parameters[1] != "dht.xml")
        {
            return;
        }
        (List<DhtListEntry> Nodes, List<DhtListEntry> Sources)? list = DhtNodeListXml.Parse(command.Parameters[2]);
        if (list == null)
        {
            return;
        }
        foreach (DhtListEntry entry in list.Value.Nodes.Take(20))
        {
            this.AddKnownNode(entry, 2);
        }
        AppLog.Info($"DHT: {node.Ip} sent {list.Value.Nodes.Count} nodes, the table holds {this._table.Count}");
        this.StartNodeSearch();
    }

    /// <summary>
    /// Method that handles STA. Code 000 with FC FWCHECK is an answer to the firewall check, with the address and port the node saw.
    /// </summary>
    private void HandleStatus(DhtNode node, AdcCommand command)
    {
        if (command.Parameters.Count == 0 || command.Parameters[0] != "000" || command.GetNamed("FC") != "FWCHECK")
        {
            return;
        }
        String? externalIp = command.GetNamed("I4");
        Int32 externalPort = 0;
        bool isValid = externalIp != null && Int32.TryParse(command.GetNamed("U4"), NumberStyles.None, CultureInfo.InvariantCulture, out externalPort);
        if (!isValid)
        {
            return;
        }
        this.SetOwnAddress(externalIp!, externalPort);
        bool isDecided = this._firewall.AddAnswer(node.Ip, externalIp!, externalPort, this.Port);
        if (isDecided)
        {
            String state = this._firewall.IsFirewalled ? "cannot be reached from the internet (firewalled)" : "can be reached from the internet";
            AppLog.Info($"DHT: the UDP port {this.Port} {state}, the own address is {this._firewall.ExternalIp}");
            this.StatusChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Method that answers the firewall check a node asked for (field FW with the port it uses inside its network): the address and port
    /// its packet came from.
    /// </summary>
    private void AnswerFirewallCheck(DhtNode node, String internalPort)
    {
        bool isOpen = internalPort == node.UdpPort.ToString(CultureInfo.InvariantCulture);
        AdcCommand answer = CreateStatus(isOpen ? "UDP port opened" : "UDP port closed");
        answer.AddNamed("FC", "FWCHECK");
        answer.AddNamed("I4", node.Ip);
        answer.AddNamed("U4", node.UdpPort.ToString(CultureInfo.InvariantCulture));
        this.Send(answer, node);
    }


    /// <summary>
    /// Method that reports a source of a file once per search: as a new source for the download queue, as a search result when a search
    /// of the user started the search, and with a request for its blocks when it has only part of the file.
    /// </summary>
    private void ReportSource(DhtSearch search, DhtListEntry source)
    {
        if (source.Cid == this._client.Cid || !this.IsGoodAddress(source.Ip, source.UdpPort) || this.IsOwnAddress(source.Ip, source.UdpPort) || !search.ReportedSources.Add(source.Cid))
        {
            return;
        }
        DhtNode node = this.FindNode(source.Cid) ?? this.AddSourceNode(source);
        this.SourceFound?.Invoke(this, new DhtSourceFoundEventArgs(search.Term, node.User, source.Size, source.IsPartial));
        if (search.QueryToken.Length > 0)
        {
            this.SearchResultReceived?.Invoke(this, new SearchResult
            {
                Hub = this,
                Nick = node.User.Nick,
                Cid = node.Cid,
                Path = search.Term,
                Size = source.Size,
                Tth = search.Term,
                FreeSlots = node.User.Slots,
                TotalSlots = node.User.Slots,
                Token = search.QueryToken,
            });
        }
        if (source.IsPartial)
        {
            _ = this.SendPartialResultAsync(node.User, String.Empty, 0, search.Term, this.GetSharedParts(search.Term) ?? [], true);
        }
    }

    /// <summary>
    /// Method that stores a user named as source, who need not be in the node table.
    /// </summary>
    private DhtNode AddSourceNode(DhtListEntry source)
    {
        DhtNode node = new(source.Cid, source.Ip, source.UdpPort)
        {
            Type = 3,
        };
        lock (this._sync)
        {
            this._users[node.Cid] = node;
        }
        return node;
    }

    /// <summary>
    /// Method that gives a new search the closest known nodes as candidates and runs its first step.
    /// </summary>
    private void StartSearch(DhtSearch search)
    {
        lock (this._sync)
        {
            foreach (DhtNode node in this._table.GetClosest(search.TermBytes, DhtOptions.BucketSize, 3))
            {
                search.AddCandidate(node);
            }
            this._searches.Add(search);
        }
        this.StepSearch(search);
    }

    /// <summary>
    /// Method that asks the next closest nodes of a search: SCH with the searched ID (TR), the kind (TY) and the token (TO).
    /// </summary>
    private void StepSearch(DhtSearch search)
    {
        List<DhtNode> next;
        lock (this._sync)
        {
            next = search.TakeNext(DhtOptions.SearchAlpha);
        }
        foreach (DhtNode node in next)
        {
            AdcCommand command = new()
            {
                Type = 'U',
                Name = "SCH",
            };
            command.AddNamed("TR", search.Term);
            command.AddNamed("TY", ((Int32)search.Type).ToString(CultureInfo.InvariantCulture));
            command.AddNamed("TO", search.Token);
            this.Send(command, node);
        }
    }

    /// <summary>
    /// Method that ends a search. A publish search sends PUB to the closest nodes that answered.
    /// </summary>
    private void FinishSearch(DhtSearch search)
    {
        if (search.Type != DhtSearchType.Store)
        {
            return;
        }
        List<DhtNode> targets;
        lock (this._sync)
        {
            targets = search.Responders
                .Order(Comparer<DhtNode>.Create((first, second) => DhtRoutingTable.CompareDistance(search.TermBytes, first.CidBytes, second.CidBytes)))
                .Take(DhtOptions.PublishTargets)
                .ToList();
        }
        foreach (DhtNode node in targets)
        {
            AdcCommand command = new()
            {
                Type = 'U',
                Name = "PUB",
            };
            command.AddNamed("TR", search.Term);
            command.AddNamed("SI", search.FileSize.ToString(CultureInfo.InvariantCulture));
            if (search.IsPartial)
            {
                command.AddNamed("PF", "1");
            }
            this.Send(command, node);
        }
        AppLog.Debug($"DHT: published {search.Term} to {targets.Count} nodes");
    }

    /// <summary>
    /// Method that starts a search for the own client ID when the table holds few nodes and no such search ran in the last two minutes.
    /// </summary>
    private void StartNodeSearch()
    {
        DateTime now = DateTime.Now;
        if (now - this._lastNodeSearch < TimeSpan.FromMinutes(2))
        {
            return;
        }
        this._lastNodeSearch = now;
        this.StartSearch(new DhtSearch(this._client.Cid, DhtSearchType.Node, CreateToken(), DhtOptions.NodeSearchLifetime));
    }

    /// <summary>
    /// Method that starts publish searches for files that are due, while fewer than DhtOptions.MaxStoreSearches run. Shared files of at least
    /// 1 MiB are published every 5 hours, files that are still downloading every hour.
    /// </summary>
    private void PublishDueFiles(DateTime now)
    {
        if (now - this._startedAt < this._options.PublishStartDelay || this._table.Count < this._options.MinimumNodesForPublish)
        {
            return;
        }
        Int32 running;
        lock (this._sync)
        {
            running = this._searches.Count(search => search.Type == DhtSearchType.Store);
        }
        if (running >= DhtOptions.MaxStoreSearches)
        {
            return;
        }
        if (now - this._publishListTime > TimeSpan.FromMinutes(5) || this._publishList.Count == 0)
        {
            this._publishList = this.GetPublishedFiles();
            this._publishListTime = now;
        }
        foreach (DhtPublishedFile file in this._publishList)
        {
            Int64 minimum = file.IsPartial ? Transfers.DownloadManager.MinimumPartialFileSize : DhtOptions.MinimumPublishSize;
            DateTime due = DateTime.MinValue;
            bool isDue = file.Size >= minimum && (!this._nextPublish.TryGetValue(file.Tth, out due) || now >= due);
            if (!isDue)
            {
                continue;
            }
            this._nextPublish[file.Tth] = now + (file.IsPartial ? DhtOptions.PartialRepublishInterval : DhtOptions.RepublishInterval);
            this.StartSearch(new DhtSearch(file.Tth, DhtSearchType.Store, CreateToken(), this._options.StoreSearchLifetime)
            {
                FileSize = file.Size,
                IsPartial = file.IsPartial,
            });
            running++;
            if (running >= DhtOptions.MaxStoreSearches)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Method that searches the next file of the download queue that has no online source and was not searched in the last 10 minutes.
    /// </summary>
    private void SearchWantedFile(DateTime now)
    {
        if (now - this._lastWantedSearch < this._options.WantedSearchInterval || this._table.Count == 0)
        {
            return;
        }
        this._lastWantedSearch = now;
        foreach ((String Tth, Int64 Size) wanted in this.GetWantedFiles())
        {
            DateTime last = DateTime.MinValue;
            bool isDue = !this._lastSearched.TryGetValue(wanted.Tth, out last) || now - last >= this._options.WantedSearchPause;
            if (!isDue)
            {
                continue;
            }
            this._lastSearched[wanted.Tth] = now;
            this.SearchFile(wanted.Tth, String.Empty);
            return;
        }
    }

    /// <summary>
    /// Method that checks the table: a node silent for DhtOptions.NodeQuietLimit is pinged and its type rises by one, and a node of
    /// type DhtOptions.RemovedNodeType is removed. Users who are only sources are kept while the table does not hold them.
    /// </summary>
    private void CheckNodes(DateTime now)
    {
        foreach (DhtNode node in this._table.GetAll())
        {
            if (now - node.LastSeen < DhtOptions.NodeQuietLimit)
            {
                continue;
            }
            if (node.Type >= DhtOptions.RemovedNodeType)
            {
                this._table.Remove(node);
                node.IsOnline = false;
                continue;
            }
            node.Type++;
            this.SendInfo(node, InfPing);
        }
        this._index.RemoveOld();
        this.StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Method that runs the periodic work: search steps and their ends, the publishing, the search for queue files, the node checks,
    /// the node search when the table is small, and saving the nodes every 10 minutes.
    /// </summary>
    private void OnTimer(Object? state)
    {
        try
        {
            DateTime now = DateTime.Now;
            List<DhtSearch> due;
            List<DhtSearch> finished;
            lock (this._sync)
            {
                finished = this._searches.Where(search => search.IsOver(now)).ToList();
                this._searches.RemoveAll(finished.Contains);
                due = this._searches.Where(search => now - search.LastStep >= DhtOptions.SearchStepInterval).ToList();
            }
            foreach (DhtSearch search in finished)
            {
                this.FinishSearch(search);
            }
            foreach (DhtSearch search in due)
            {
                this.StepSearch(search);
            }
            this.PublishDueFiles(now);
            this.SearchWantedFile(now);
            if (now - this._lastNodeCheck >= DhtOptions.NodeCheckInterval)
            {
                this._lastNodeCheck = now;
                this.CheckNodes(now);
            }
            if (this._table.Count > 0 && this._table.Count < 20)
            {
                this.StartNodeSearch();
            }
            if (now - this._lastSave >= TimeSpan.FromMinutes(10))
            {
                this._lastSave = now;
                this.SaveNodes();
            }
        }
        catch (Exception exception)
        {
            AppLog.Error("DHT: periodic work failed", exception);
        }
    }


    /// <summary>
    /// Method that sends INF to a node: TY with the flags, the client name, nick and slots, and in SU the features: ADC0 for encrypted
    /// connections, TCP4 in active mode, UDP4 when the firewall check found the UDP port reachable.
    /// </summary>
    private void SendInfo(DhtNode node, Int32 type)
    {
        this.SendInfo(node.Ip, node.UdpPort, type, node.CidBytes, this.GetUdpKey(node));
    }

    /// <summary>
    /// Method that sends INF to an address, encrypted when the client ID of the receiver is given.
    /// </summary>
    private void SendInfo(String ip, Int32 port, Int32 type, Byte[]? targetCid, Byte[]? udpKey)
    {
        AdcCommand command = new()
        {
            Type = 'U',
            Name = "INF",
        };
        command.AddNamed("TY", type.ToString(CultureInfo.InvariantCulture));
        command.AddNamed("AP", this._client.ClientName);
        command.AddNamed("VE", this._client.ClientVersion);
        command.AddNamed("NI", this._client.Nick);
        command.AddNamed("SL", this._client.UploadSlots.ToString(CultureInfo.InvariantCulture));
        List<String> features = [];
        if (this._client.TlsIdentity != null)
        {
            features.Add("ADC0");
        }
        if (this._client.Mode == ConnectionMode.Active)
        {
            features.Add("TCP4");
        }
        if (this._firewall.IsKnown && !this._firewall.IsFirewalled)
        {
            features.Add("UDP4");
        }
        command.AddNamed("SU", String.Join(',', features));
        this.Send(command, ip, port, targetCid, udpKey);
    }

    /// <summary>
    /// Method that sends "GET nodes dht.xml", the request for a list of nodes.
    /// </summary>
    private void SendGetNodes(String ip, Int32 port, Byte[]? targetCid, Byte[]? udpKey)
    {
        AdcCommand command = new()
        {
            Type = 'U',
            Name = "GET",
        };
        command.Parameters.Add("nodes");
        command.Parameters.Add("dht.xml");
        this.Send(command, ip, port, targetCid, udpKey);
    }

    /// <summary>
    /// Method that sends CTM with the own TCP port in active mode, and RCM in passive mode.
    /// </summary>
    private void SendConnectionRequest(DhtNode node, String protocol, String token)
    {
        bool isActive = this._client.Mode == ConnectionMode.Active;
        AdcCommand command = new()
        {
            Type = 'U',
            Name = isActive ? "CTM" : "RCM",
        };
        command.Parameters.Add(protocol);
        if (isActive)
        {
            command.Parameters.Add(this._client.TcpPort.ToString(CultureInfo.InvariantCulture));
        }
        command.Parameters.Add(token);
        this.Send(command, node);
    }

    /// <summary>
    /// Method that sends the connection request that waited for a node to answer INF with the flag for a connection.
    /// Requests older than two minutes are dropped.
    /// </summary>
    private void SendPendingConnection(DhtNode node)
    {
        (String Protocol, String Token, DateTime AskedAt) pending = default;
        bool hasPending;
        lock (this._sync)
        {
            hasPending = this._pendingConnections.Remove(node.Cid, out pending);
        }
        if (hasPending && DateTime.Now - pending.AskedAt < TimeSpan.FromMinutes(2))
        {
            this.SendConnectionRequest(node, pending.Protocol, pending.Token);
        }
    }

    /// <summary>
    /// Method that sends a command to a node, encrypted with its UDP key when the key was made for the current own address.
    /// </summary>
    private void Send(AdcCommand command, DhtNode node)
    {
        this.Send(command, node.Ip, node.UdpPort, node.CidBytes, this.GetUdpKey(node));
    }

    /// <summary>
    /// Method that sends a command: it adds FW while the firewall check asks this address, and UK, the UDP key of this client for the
    /// address, so the receiver can encrypt its answers. SCH and GET are recorded, so their answers are accepted.
    /// </summary>
    private void Send(AdcCommand command, String ip, Int32 port, Byte[]? targetCid, Byte[]? udpKey)
    {
        DhtSocket? socket = this._socket;
        if (socket == null || !this.IsGoodAddress(ip, port))
        {
            return;
        }
        command.Type = 'U';
        command.Cid = this._client.Cid;
        if (this._firewall.ShouldAsk(ip))
        {
            command.AddNamed("FW", this.Port.ToString(CultureInfo.InvariantCulture));
        }
        command.AddNamed("UK", Base32.Encode(DhtPacketCodec.ComputeUdpKey(this._dhtKey, ip)));
        if (command.Name == "SCH" || command.Name == "GET")
        {
            this._flood.TrackRequest(ip, command.Name);
        }
        String line = $"{command}\n";
        Byte[] packet = DhtPacketCodec.Encode(line, targetCid, udpKey);
        String way = targetCid == null ? "not encrypted" : udpKey != null ? "encrypted with its UDP key" : "encrypted with its client ID";
        AppLog.Debug($"DHT: >> {ip}:{port} ({way}): {(line.Length > 400 ? line[..400] : line.TrimEnd('\n'))}", LogCategory.Protocol);
        socket.Send(packet, new IPEndPoint(IPAddress.Parse(ip), port));
    }

    /// <summary>
    /// Method that returns the UDP key of a node when it was made for the current own address, otherwise null.
    /// </summary>
    private Byte[]? GetUdpKey(DhtNode node)
    {
        return node.UdpKey != null && node.UdpKeyAddress == this._firewall.ExternalIp ? node.UdpKey : null;
    }


    /// <summary>
    /// Method that downloads the list of a bootstrap address, "address?cid=…&amp;encryption=1", with "&amp;u4=port" in active mode so the
    /// list server can store this client. The list is zlib-compressed XML. Each listed node is asked for its nodes.
    /// </summary>
    private async Task LoadBootstrapListAsync(String url)
    {
        String separator = url.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        String address = $"{url}{separator}cid={this._client.Cid}&encryption=1";
        if (this._client.Mode == ConnectionMode.Active)
        {
            address += $"&u4={this.Port.ToString(CultureInfo.InvariantCulture)}";
        }
        try
        {
            Byte[] compressed = await this._http.GetByteArrayAsync(address).ConfigureAwait(false);
            using MemoryStream input = new(compressed);
            using ZLibStream zlib = new(input, CompressionMode.Decompress);
            using StreamReader reader = new(zlib, Encoding.UTF8);
            String xml = await reader.ReadToEndAsync().ConfigureAwait(false);
            (List<DhtListEntry> Nodes, List<DhtListEntry> Sources)? list = DhtNodeListXml.Parse(xml);
            if (list == null)
            {
                AppLog.Warn($"DHT: the bootstrap list from {url} is not valid XML");
                return;
            }
            foreach (DhtListEntry entry in list.Value.Nodes.Take(50))
            {
                this.SendGetNodes(entry.Ip, entry.UdpPort, Base32.Decode(entry.Cid), null);
            }
            AppLog.Info($"DHT: the bootstrap list from {url} names {list.Value.Nodes.Count} nodes");
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidDataException or IOException)
        {
            AppLog.Warn($"DHT: the bootstrap list from {url} could not be loaded: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that saves the nodes of the table in dht.json.
    /// </summary>
    private void SaveNodes()
    {
        try
        {
            this._store.Save(this._table.GetAll());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"DHT: saving the nodes failed: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that stores the own address and port another node reported in an answer to the firewall check, and removes nodes with
    /// that address and port from the table. Node lists can name the own client under an earlier client ID, and packets to it would
    /// return to this client.
    /// </summary>
    private void SetOwnAddress(String ip, Int32 port)
    {
        this._ownReportedIp = ip;
        this._ownReportedPort = port;
        foreach (DhtNode node in this._table.GetAll().Where(candidate => this.IsOwnAddress(candidate.Ip, candidate.UdpPort)))
        {
            this._table.Remove(node);
            lock (this._sync)
            {
                this._users.Remove(node.Cid);
            }
            AppLog.Debug($"DHT: node {node.Cid} has the own address and was removed");
        }
    }

    /// <summary>
    /// Method that tells whether an address and port are those of this client, as other nodes reported them. Both must match, so another
    /// client on the same computer or behind the same router stays a node.
    /// </summary>
    private bool IsOwnAddress(String ip, Int32 port)
    {
        return this._ownReportedIp.Length > 0 && ip == this._ownReportedIp && (port == this._ownReportedPort || port == this.Port);
    }

    /// <summary>
    /// Method that tells whether packets from or to an address are used: public IPv4 addresses with a port from 1024, as in StrongDC++.
    /// DhtOptions.AllowPrivateAddresses also allows private and loopback addresses, for tests on one computer.
    /// </summary>
    private bool IsGoodAddress(String ip, Int32 port)
    {
        IPAddress? address = null;
        bool isIpv4 = IPAddress.TryParse(ip, out address) && address.AddressFamily == AddressFamily.InterNetwork;
        if (port < 1024 || port > 65535 || !isIpv4)
        {
            return false;
        }
        return this._options.AllowPrivateAddresses || PortMapper.IsPublicAddress(ip);
    }

    /// <summary>
    /// Method that finds a known node or source by client ID.
    /// </summary>
    private DhtNode? FindNode(String cid)
    {
        lock (this._sync)
        {
            DhtNode? node = null;
            this._users.TryGetValue(cid, out node);
            return node;
        }
    }

    /// <summary>
    /// Method that makes a list entry of a node.
    /// </summary>
    private static DhtListEntry ToEntry(DhtNode node)
    {
        return new DhtListEntry
        {
            Cid = node.Cid,
            Ip = node.Ip,
            UdpPort = node.UdpPort,
        };
    }

    /// <summary>
    /// Method that creates a STA command with code 000 (success) and a description.
    /// </summary>
    private static AdcCommand CreateStatus(String description)
    {
        AdcCommand command = new()
        {
            Type = 'U',
            Name = "STA",
        };
        command.Parameters.Add("000");
        command.Parameters.Add(description);
        return command;
    }

    /// <summary>
    /// Method that creates a search token: a random 32-bit number as text, as StrongDC++ uses.
    /// </summary>
    private static String CreateToken()
    {
        return ((UInt32)RandomNumberGenerator.GetInt32(Int32.MaxValue)).ToString(CultureInfo.InvariantCulture);
    }


    /// <summary>
    /// Files to publish: shared files and files that are still downloading. DcClient sets it.
    /// </summary>
    public Func<IReadOnlyList<DhtPublishedFile>> GetPublishedFiles { get; set; } = () => [];

    /// <summary>
    /// Files of the download queue without an online source, with TTH and size. DcClient sets it.
    /// </summary>
    public Func<IReadOnlyList<(String Tth, Int64 Size)>> GetWantedFiles { get; set; } = () => [];

    /// <summary>
    /// Blocks this client has of a file that is still downloading, or null. DcClient sets it.
    /// </summary>
    public Func<String, List<(Int32 Start, Int32 End)>?> GetSharedParts { get; set; } = tth => null;

    /// <summary>
    /// UDP port the DHT uses.
    /// </summary>
    public Int32 Port { get; private set; }

    /// <summary>
    /// Limits and times of the DHT. Tests set other values before StartAsync.
    /// </summary>
    internal DhtOptions Options
    {
        get => this._options;
        set => this._options = value;
    }

    /// <summary>
    /// Number of nodes in the table.
    /// </summary>
    public Int32 NodeCount => this._table.Count;

    /// <summary>
    /// Whether the firewall check finished.
    /// </summary>
    public bool IsFirewallKnown => this._firewall.IsKnown;

    /// <summary>
    /// Whether the firewall check found the UDP port unreachable.
    /// </summary>
    public bool IsFirewalled => this._firewall.IsFirewalled;

    /// <summary>
    /// Whether the DHT is running.
    /// </summary>
    public bool IsRunning => this._socket != null;

    /// <summary>
    /// Address of the DHT as a hub, used as the hub address of its sources in the queue.
    /// </summary>
    public String Address => NetworkAddress;

    /// <summary>
    /// Empty: the DHT has no hub address.
    /// </summary>
    public String EndPointText => String.Empty;

    /// <summary>
    /// Name shown for the DHT.
    /// </summary>
    public String Name => "DHT";

    /// <summary>
    /// Empty: the DHT has no topic.
    /// </summary>
    public String Topic => String.Empty;

    /// <summary>
    /// Connected while the DHT runs.
    /// </summary>
    public HubState State => this._socket != null ? HubState.Connected : HubState.Disconnected;

    /// <summary>
    /// True: transfers with DHT users use the ADC peer protocol.
    /// </summary>
    public bool IsAdc => true;

    /// <summary>
    /// Own nick.
    /// </summary>
    public String OwnNick => this._client.Nick;

    /// <summary>
    /// False: the DHT has no operators.
    /// </summary>
    public bool IsOperator => false;

    /// <summary>
    /// False: the DHT has no registration.
    /// </summary>
    public bool IsRegistered => false;

    /// <summary>
    /// UTF-8.
    /// </summary>
    public Encoding Encoding => Encoding.UTF8;

    /// <summary>
    /// "utf-8".
    /// </summary>
    public String EncodingName => "utf-8";

    /// <summary>
    /// "utf-8".
    /// </summary>
    public String EncodingSetting => "utf-8";

    /// <summary>
    /// False.
    /// </summary>
    public bool CanChangeEncoding => false;

    /// <summary>
    /// Own address as the firewall check found it, or null.
    /// </summary>
    public String? OwnIp => this._firewall.ExternalIp.Length > 0 ? this._firewall.ExternalIp : null;

    /// <summary>
    /// Time the DHT started, or null.
    /// </summary>
    public DateTime? LoggedInAt => this._socket != null ? this._startedAt : null;

    /// <summary>
    /// Number of nodes in the table.
    /// </summary>
    public Int32 UserCount => this._table.Count;

    /// <summary>
    /// 0: the DHT does not report share sizes.
    /// </summary>
    public Int64 TotalShare => 0;

#pragma warning disable CS0067
    /// <summary>
    /// Event that is never raised.
    /// </summary>
    public event EventHandler? UserCommandsChanged;

    /// <summary>
    /// Event raised when the DHT starts or stops.
    /// </summary>
    public event EventHandler? StateChanged;

    /// <summary>
    /// Event that is never raised.
    /// </summary>
    public event EventHandler? InfoChanged;

    /// <summary>
    /// Event raised when a node sent its INF.
    /// </summary>
    public event EventHandler<HubUser>? UserUpdated;

    /// <summary>
    /// Event that is never raised.
    /// </summary>
    public event EventHandler<HubUser>? UserLeft;

    /// <summary>
    /// Event that is never raised.
    /// </summary>
    public event EventHandler? UsersCleared;

    /// <summary>
    /// Event that is never raised.
    /// </summary>
    public event EventHandler<ChatMessage>? ChatReceived;

    /// <summary>
    /// Event that is never raised.
    /// </summary>
    public event EventHandler<PrivateMessageEventArgs>? PrivateReceived;

    /// <summary>
    /// Event that is never raised.
    /// </summary>
    public event EventHandler? PasswordRequested;

    /// <summary>
    /// Event that is never raised.
    /// </summary>
    public event EventHandler<IncomingSearch>? SearchRequested;
#pragma warning restore CS0067

    /// <summary>
    /// Event raised for each source a search of the user found.
    /// </summary>
    public event EventHandler<SearchResult>? SearchResultReceived;

    /// <summary>
    /// Event raised when a node tells which blocks of a file it has.
    /// </summary>
    public event EventHandler<PartialSearchResult>? PartialResultReceived;

    /// <summary>
    /// Event raised when a node asks this client to open a transfer connection.
    /// </summary>
    public event EventHandler<PeerConnectionRequest>? PeerConnectionRequested;

    /// <summary>
    /// Event raised for each source any search found, also the searches of the download queue.
    /// </summary>
    public event EventHandler<DhtSourceFoundEventArgs>? SourceFound;

    /// <summary>
    /// Event raised when the number of nodes or the result of the firewall check changed, or the DHT started or stopped.
    /// </summary>
    public event EventHandler? StatusChanged;

    /// <summary>
    /// Hub address the DHT has for the transfer code and in the queue.
    /// </summary>
    public const String NetworkAddress = "DHT";

    /// <summary>
    /// INF flag asking for the INF of the receiver in return.
    /// </summary>
    private const Int32 InfPing = 1;

    /// <summary>
    /// INF flag telling that the sender is ready for connection requests from the receiver.
    /// </summary>
    private const Int32 InfConnection = 2;

    private const String PeerProtocol = "ADC/1.0";
    private const String SecurePeerProtocol = "ADCS/0.10";
    private readonly IClientContext _client;
    private DhtOptions _options;
    private readonly DhtStore _store;
    private readonly Byte[] _ownCid;
    private readonly DhtRoutingTable _table;
    private readonly HttpClient _http;
    private readonly DhtSourceIndex _index = new();
    private readonly DhtFloodGuard _flood = new();
    private readonly DhtFirewallCheck _firewall = new();
    private readonly Lock _sync = new();
    private readonly Dictionary<String, DhtNode> _users = new(StringComparer.Ordinal);
    private readonly List<DhtSearch> _searches = [];
    private readonly HashSet<String> _bootstrapAddresses = new(StringComparer.Ordinal);
    private readonly Dictionary<String, (String Protocol, String Token, DateTime AskedAt)> _pendingConnections = new(StringComparer.Ordinal);
    private readonly Dictionary<String, DateTime> _nextPublish = new(StringComparer.Ordinal);
    private readonly Dictionary<String, DateTime> _lastSearched = new(StringComparer.Ordinal);
    private IReadOnlyList<DhtPublishedFile> _publishList = [];
    private DateTime _publishListTime = DateTime.MinValue;
    private DateTime _lastWantedSearch = DateTime.MinValue;
    private DateTime _lastNodeCheck = DateTime.Now;
    private DateTime _lastNodeSearch = DateTime.MinValue;
    private DateTime _lastSave = DateTime.Now;
    private DateTime _startedAt = DateTime.Now;
    private String _ownReportedIp = String.Empty;
    private Int32 _ownReportedPort;
    private Byte[] _dhtKey = new Byte[TigerHash.HashSize];
    private DhtSocket? _socket;
    private Timer? _timer;
}
