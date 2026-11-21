using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using DcAvalonia.Core.Chat;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Hubs.Nmdc;
using DcAvalonia.Core.Net;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that opens and accepts peer connections, tracks connection tokens and starts the NMDC and ADC peer sessions.
/// </summary>
public sealed class ConnectionManager : IAsyncDisposable
{
    /// <summary>
    /// Constructor that subscribes to incoming connections and to connection requests from hubs.
    /// </summary>
    public ConnectionManager(Listener listener, HubManager hubs, DownloadManager downloads, UploadManager uploads, TransferTracker transfers, IClientContext client)
    {
        this._listener = listener;
        this._hubs = hubs;
        this.Downloads = downloads;
        this.Uploads = uploads;
        this.Transfers = transfers;
        this.Client = client;
        this.PeerChats = new PeerChatManager(this);
        this._listener.ConnectionAccepted += this.OnConnectionAccepted;
        this._hubs.PeerConnectionRequested += this.OnPeerConnectionRequested;
    }

    /// <summary>
    /// Method that builds the key a session registers under: hub, user and direction.
    /// </summary>
    public static String MakeSessionKey(IHub hub, HubUser user, bool isDownload)
    {
        String userId = user.Cid.Length > 0 ? user.Cid : user.Nick;
        String direction = isDownload ? "D" : "U";
        return $"{direction}|{hub.Address}|{userId}";
    }

    /// <summary>
    /// Method that asks a user for a download connection. The token marks the connection as ours to download on.
    /// </summary>
    public async Task RequestConnectionAsync(IHub hub, HubUser user)
    {
        String token = PeerTransferHelper.CreateToken();
        DateTime now = DateTime.Now;
        this._downloadTokens[token] = now;
        this._pendingRequests[MakeSessionKey(hub, user, true)] = now;
        try
        {
            await this.WaitForRequestTurnAsync(hub).ConfigureAwait(false);
            await hub.RequestPeerConnectionAsync(user, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (this._shutdown.IsCancellationRequested)
        {
            // The client is closing while the request waited for its turn. Nothing is sent.
        }
        catch (Exception exception)
        {
            AppLog.Warn($"Connection request to {user.Nick} failed: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that asks a user for a connection that carries private messages only (the ADC extension CCPM).
    /// The request waits for its turn like a download request, so the hub does not see a burst of requests.
    /// </summary>
    internal async Task RequestChatConnectionAsync(IHub hub, HubUser user)
    {
        String token = PeerTransferHelper.CreateToken();
        this._chatTokens[token] = DateTime.Now;
        try
        {
            await this.WaitForRequestTurnAsync(hub).ConfigureAwait(false);
            await hub.RequestPeerConnectionAsync(user, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (this._shutdown.IsCancellationRequested)
        {
            // The client is closing while the request waited for its turn. Nothing is sent.
        }
        catch (Exception exception)
        {
            AppLog.Warn($"Private message connection request to {user.Nick} failed: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that returns the users of a hub whose IPv4 or IPv6 address is the given one.
    /// </summary>
    private static List<HubUser> FindUsersByAddress(IHub hub, String host)
    {
        return hub.GetUsers()
            .Where(user => !user.IsSelf && (user.Ip == host || user.Ip6 == host))
            .ToList();
    }

    /// <summary>
    /// Method that returns the text shown in the queue when the connection to a user who answered could not be opened.
    /// With NAT traversal both sides were passive and the attempt went through both routers. A failed TLS handshake means that the
    /// connection was open but the two clients found no common encryption. Anything else means the address could not be reached.
    /// </summary>
    private static String DescribeConnectFailure(PeerConnectionRequest request, HubUser user, Exception exception)
    {
        if (request.LocalPort > 0)
        {
            return $"The connection with {user.Nick} through both routers (NAT traversal) did not come through. At least one of the two routers does not keep the port number of outgoing connections.";
        }
        bool isTlsFailure = exception.InnerException is Org.BouncyCastle.Tls.TlsException || exception.Message.StartsWith("The TLS handshake failed", StringComparison.Ordinal);
        if (isTlsFailure)
        {
            return $"{user.Nick} answered and the connection opened, but the two clients found no common encryption ({exception.Message}).";
        }
        return $"{user.Nick} answered, but the address {request.Host}:{request.Port} could not be reached. Their router or firewall lets no connection in.";
    }

    /// <summary>
    /// Method that waits until the next connection request may be sent to the hub. Requests to one hub are sent at least
    /// RequestSpacing apart. Hubs count connection requests per minute and warn or disconnect a client that sends many at once,
    /// for example "You are hammering the hub (360 times / min) with the RCM command", which happened when twelve
    /// file lists were queued at the same moment.
    /// </summary>
    private async Task WaitForRequestTurnAsync(IHub hub)
    {
        TimeSpan delay;
        lock (this._requestTurns)
        {
            DateTime now = DateTime.Now;
            DateTime turn = now;
            DateTime next = DateTime.MinValue;
            bool found = this._requestTurns.TryGetValue(hub.Address, out next);
            if (found && next > now)
            {
                turn = next;
            }
            this._requestTurns[hub.Address] = turn + RequestSpacing;
            delay = turn - now;
        }
        if (delay > TimeSpan.Zero)
        {
            await Task.Delay(delay, this._shutdown.Token).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that checks whether one more connection request to the hub may be added to the wait line. The line is kept shorter
    /// than RequestBacklogLimit, so with many waiting users on one hub the requests do not pile up faster than they are sent.
    /// </summary>
    public bool HasRequestRoom(IHub hub)
    {
        lock (this._requestTurns)
        {
            DateTime next = DateTime.MinValue;
            bool found = this._requestTurns.TryGetValue(hub.Address, out next);
            return !found || next - DateTime.Now < RequestBacklogLimit;
        }
    }

    /// <summary>
    /// Method that checks whether a download connection to the user is open or was requested a short time ago.
    /// </summary>
    public bool HasSession(IHub hub, HubUser user)
    {
        String key = MakeSessionKey(hub, user, true);
        bool open = this._sessions.ContainsKey(key);
        if (open)
        {
            return true;
        }
        DateTime requested = DateTime.MinValue;
        bool pending = this._pendingRequests.TryGetValue(key, out requested);
        return pending && DateTime.Now - requested < _pendingTimeout;
    }

    /// <summary>
    /// Method that stops all sessions and unsubscribes from events. A second call does nothing.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        bool wasDisposed = Interlocked.Exchange(ref this._disposed, 1) == 1;
        if (wasDisposed)
        {
            return;
        }
        this._listener.ConnectionAccepted -= this.OnConnectionAccepted;
        this._hubs.PeerConnectionRequested -= this.OnPeerConnectionRequested;
        this.PeerChats.CloseAll();
        this._shutdown.Cancel();
        Task[] running = [.. this._sessionTasks.Keys];
        try
        {
            await Task.WhenAll(running).WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is TimeoutException or OperationCanceledException)
        {
            AppLog.Info("Some peer sessions did not stop within 3 seconds");
        }
        this._shutdown.Dispose();
    }

    /// <summary>
    /// Method that records an open session.
    /// </summary>
    internal void RegisterSession(String key)
    {
        this._sessions.AddOrUpdate(key, 1, (existingKey, count) => count + 1);
        DateTime requested = DateTime.MinValue;
        this._pendingRequests.TryRemove(key, out requested);
    }

    /// <summary>
    /// Method that removes a closed session and lets the download manager start the next download.
    /// </summary>
    internal void UnregisterSession(String key)
    {
        Int32 count = 0;
        bool found = this._sessions.TryGetValue(key, out count);
        if (found && count > 1)
        {
            this._sessions[key] = count - 1;
        }
        else
        {
            this._sessions.TryRemove(key, out count);
        }
        this.Downloads.TryStartDownloads();
    }

    /// <summary>
    /// Method that removes a download token. It returns true when this client created the token.
    /// </summary>
    internal bool ConsumeDownloadToken(String token)
    {
        DateTime created = DateTime.MinValue;
        bool found = this._downloadTokens.TryRemove(token, out created);
        return found && DateTime.Now - created < TimeSpan.FromMinutes(5);
    }

    /// <summary>
    /// Method that returns true when this client created the token for a private message connection less than 5 minutes ago.
    /// The token stays stored.
    /// </summary>
    internal bool IsChatToken(String token)
    {
        DateTime created = DateTime.MinValue;
        bool found = this._chatTokens.TryGetValue(token, out created);
        return found && DateTime.Now - created < TimeSpan.FromMinutes(5);
    }

    /// <summary>
    /// Method that removes a token for a private message connection. It returns true when this client created it less than 5 minutes ago.
    /// </summary>
    internal bool ConsumeChatToken(String token)
    {
        DateTime created = DateTime.MinValue;
        bool found = this._chatTokens.TryRemove(token, out created);
        return found && DateTime.Now - created < TimeSpan.FromMinutes(5);
    }

    /// <summary>
    /// Method that finds the connected NMDC hub a nick is on.
    /// </summary>
    internal IHub? FindNmdcHubForNick(String nick)
    {
        foreach (IHub hub in this._hubs.GetHubs())
        {
            if (hub.IsAdc || hub.State != HubState.Connected)
            {
                continue;
            }
            HubUser? user = hub.FindUserByNick(nick);
            if (user != null)
            {
                return hub;
            }
        }
        return null;
    }

    /// <summary>
    /// Method that finds the ADC hub and user with a CID.
    /// </summary>
    internal (IHub? Hub, HubUser? User) FindAdcUser(String cid)
    {
        foreach (IHub hub in this._hubs.GetHubsAndNetworks())
        {
            if (!hub.IsAdc)
            {
                continue;
            }
            HubUser? user = hub.FindUserByCid(cid);
            if (user != null)
            {
                return (hub, user);
            }
        }
        return (null, null);
    }

    /// <summary>
    /// Method that starts a task for an accepted socket.
    /// </summary>
    private void OnConnectionAccepted(Object? sender, Socket socket)
    {
        this.StartTracked(() => this.HandleIncomingAsync(socket));
    }

    /// <summary>
    /// Method that starts a task for an outgoing connection request.
    /// </summary>
    private void OnPeerConnectionRequested(Object? sender, PeerConnectionRequest request)
    {
        // A request is refused while MaxConnectionsPerAddress connections to the same address and port are open, as DC++ does
        // (checkIpFlood), so a hub or a client cannot make this client open many connections to one address at the same time.
        // Requests one after the other stay allowed: a file list, two files and a private message connection to one user within a
        // minute. An earlier limit of four connections per minute refused the last of them.
        String endPoint = $"{request.Host}:{request.Port}";
        lock (this._openConnections)
        {
            Int32 open = 0;
            this._openConnections.TryGetValue(endPoint, out open);
            if (open >= MaxConnectionsPerAddress)
            {
                AppLog.Info($"Connection request to {endPoint} ignored: {MaxConnectionsPerAddress} connections to that address are open");
                return;
            }
            this._openConnections[endPoint] = open + 1;
        }
        this.StartTracked(async () =>
        {
            try
            {
                await this.ConnectOutgoingAsync(request).ConfigureAwait(false);
            }
            finally
            {
                this.ReleaseOpenConnection(endPoint);
            }
        });
    }

    /// <summary>
    /// Method that counts one connection to an address and port as closed.
    /// </summary>
    private void ReleaseOpenConnection(String endPoint)
    {
        lock (this._openConnections)
        {
            Int32 open = 0;
            this._openConnections.TryGetValue(endPoint, out open);
            if (open <= 1)
            {
                this._openConnections.Remove(endPoint);
                return;
            }
            this._openConnections[endPoint] = open - 1;
        }
    }

    /// <summary>
    /// Method that detects the protocol of an incoming connection from its first byte and starts the session.
    /// </summary>
    private async Task HandleIncomingAsync(Socket socket)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(this._shutdown.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        LineConnection connection;
        try
        {
            // Plain and encrypted connections arrive on the same port. AcceptAsync runs the TLS handshake when the other client starts one.
            connection = await LineConnection.AcceptAsync(socket, (Byte)'|', this.Client.TlsIdentity, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or SocketException)
        {
            AppLog.Info($"Incoming connection closed before the handshake: {exception.Message}");
            socket.Dispose();
            return;
        }
        try
        {
            Int32 first = await connection.PeekByteAsync(timeout.Token).ConfigureAwait(false);
            if (first == '$')
            {
                NmdcPeerSession nmdcSession = new(this, connection, null, true, this._shutdown.Token);
                await nmdcSession.RunAsync().ConfigureAwait(false);
                return;
            }
            if (first == 'C')
            {
                connection.Separator = (Byte)'\n';
                AdcPeerSession adcSession = new(this, connection, null, null, String.Empty, true, this._shutdown.Token);
                await adcSession.RunAsync().ConfigureAwait(false);
                return;
            }
            await connection.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or SocketException)
        {
            AppLog.Info($"Incoming connection closed before the handshake: {exception.Message}");
            await connection.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that connects to another client after a ConnectToMe and starts the session.
    /// </summary>
    private async Task ConnectOutgoingAsync(PeerConnectionRequest request)
    {
        TlsIdentity? identity = this.Client.TlsIdentity;
        if (request.UseTls && identity == null)
        {
            AppLog.Info($"Skipped an encrypted peer connection request to {request.Host}:{request.Port}, since encrypted connections are turned off in the settings");
            return;
        }
        if (request.Port <= 0)
        {
            // AirDC++ 4.30 in passive mode answers a NAT traversal request with port 0. No connection can be opened to that port.
            AppLog.Info($"Skipped a peer connection request to {request.Host} with port {request.Port}");
            IEnumerable<HubUser> answered = request.User != null ? [request.User] : FindUsersByAddress(request.Hub, request.Host);
            foreach (HubUser user in answered)
            {
                this.Downloads.SetSourceResult(request.Hub, user, $"{user.Nick} answered the connection request without a port number (port 0), so no connection can be opened while you are both in passive mode. AirDC++ 4.30 answers this way.");
            }
            return;
        }
        Byte separator = request.Hub.IsAdc ? (Byte)'\n' : (Byte)'|';
        LineConnection connection;
        try
        {
            if (request.LocalPort > 0)
            {
                // NAT traversal: both clients connect to each other from the port of their hub connection.
                String? expected = request.User != null && request.User.Keyprint.Length > 0 ? request.User.Keyprint : null;
                connection = await LineConnection.ConnectFromLocalPortAsync(request.Host, request.Port, request.LocalPort, request.UseTls ? identity : null, request.AcceptsHandshake, expected, separator, this._shutdown.Token).ConfigureAwait(false);
            }
            else if (request.UseTls)
            {
                // An ADC user announces the keyprint of its certificate on the hub. A connection that presents another certificate is refused.
                String? keyprint = request.User != null && request.User.Keyprint.Length > 0 ? request.User.Keyprint : null;
                connection = await LineConnection.ConnectSecurePeerAsync(request.Host, request.Port, identity!, keyprint, separator, this._shutdown.Token).ConfigureAwait(false);
            }
            else
            {
                connection = await LineConnection.ConnectAsync(request.Host, request.Port, false, null, separator, this._shutdown.Token).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException or IOException)
        {
            AppLog.Info($"Peer connection to {request.Host}:{request.Port} failed: {exception.Message}");
            bool isChat = request.Hub.IsAdc && request.User != null && this.IsChatToken(request.Token);
            if (isChat)
            {
                this.ConsumeChatToken(request.Token);
                this.PeerChats.ReportFailure(request.Hub, request.User!, $"The direct connection to {request.User!.Nick} could not be opened: {exception.Message}");
                return;
            }

            // NMDC does not say which user a connection request came from. The users are then found by the address in the request,
            // when the hub reported the addresses of its users.
            IEnumerable<HubUser> users = request.User != null ? [request.User] : FindUsersByAddress(request.Hub, request.Host);
            foreach (HubUser user in users)
            {
                this.Downloads.SetSourceResult(request.Hub, user, DescribeConnectFailure(request, user, exception));
            }
            return;
        }
        String way = request.LocalPort > 0 ? " through both routers (NAT traversal)" : String.Empty;
        AppLog.Info($"Peer connection to {request.Host}:{request.Port}{way} opened, encrypted {connection.IsSecure}");
        if (request.Hub.IsAdc)
        {
            AdcPeerSession adcSession = new(this, connection, request.Hub, request.User, request.Token, request.AcceptsHandshake, this._shutdown.Token);
            await adcSession.RunAsync().ConfigureAwait(false);
            return;
        }
        NmdcPeerSession nmdcSession = new(this, connection, request.Hub, request.AcceptsHandshake, this._shutdown.Token);
        await nmdcSession.RunAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Method that runs a session task and keeps it in the list until it ends, so DisposeAsync can wait for it.
    /// </summary>
    private void StartTracked(Func<Task> work)
    {
        Task task = Task.Run(async () =>
        {
            try
            {
                await work().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                AppLog.Error("Peer session failed", exception);
            }
        });
        this._sessionTasks[task] = 0;
        task.ContinueWith(finished =>
        {
            Byte marker = 0;
            this._sessionTasks.TryRemove(finished, out marker);
        }, TaskScheduler.Default);
    }

    /// <summary>
    /// Download manager used by the sessions.
    /// </summary>
    internal DownloadManager Downloads { get; }

    /// <summary>
    /// Upload manager used by the sessions.
    /// </summary>
    internal UploadManager Uploads { get; }

    /// <summary>
    /// Transfer tracker used by the sessions.
    /// </summary>
    internal TransferTracker Transfers { get; }

    /// <summary>
    /// Client data used by the sessions.
    /// </summary>
    internal IClientContext Client { get; }

    /// <summary>
    /// Private messages over direct encrypted connections with other clients.
    /// </summary>
    public PeerChatManager PeerChats { get; }

    /// <summary>
    /// Encoding for NMDC connections whose hub is not known yet.
    /// </summary>
    internal Encoding DefaultNmdcEncoding => NmdcHub.ResolveEncoding(this.Client.DefaultNmdcEncoding);

    /// <summary>
    /// Number of open peer sessions.
    /// </summary>
    public Int32 SessionCount => this._sessions.Values.Sum();

    /// <summary>
    /// Shortest time between two connection requests to the same hub. A test that needs two connections at the same moment sets it to zero.
    /// </summary>
    internal TimeSpan RequestSpacing { get; set; } = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Longest wait line of connection requests to one hub.
    /// </summary>
    internal static readonly TimeSpan RequestBacklogLimit = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Largest number of connections to one address and port that are open at the same time in answer to connection requests.
    /// DC++ uses the same number.
    /// </summary>
    internal const Int32 MaxConnectionsPerAddress = 5;

    private static readonly TimeSpan _pendingTimeout = TimeSpan.FromSeconds(45);
    private readonly Listener _listener;
    private readonly HubManager _hubs;
    private readonly ConcurrentDictionary<String, DateTime> _downloadTokens = new();
    private readonly ConcurrentDictionary<String, DateTime> _chatTokens = new();
    // Number of open connections by "address:port", counted from the request until the session ends.
    private readonly Dictionary<String, Int32> _openConnections = [];
    private readonly ConcurrentDictionary<String, DateTime> _pendingRequests = new();
    private readonly Dictionary<String, DateTime> _requestTurns = [];
    private readonly ConcurrentDictionary<String, Int32> _sessions = new();
    private readonly ConcurrentDictionary<Task, Byte> _sessionTasks = new();
    private readonly CancellationTokenSource _shutdown = new();
    // 1 after DisposeAsync started, so a second call returns at once.
    private Int32 _disposed;
}
