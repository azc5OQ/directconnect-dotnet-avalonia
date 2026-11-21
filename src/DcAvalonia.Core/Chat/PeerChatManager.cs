using System.Text;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Hubs.Adc;
using DcAvalonia.Core.Net;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.Core.Chat;

/// <summary>
/// Class that sends private messages directly to other clients over an encrypted connection, as the ADC extension CCPM describes,
/// and through the hub when that is not possible. Both clients must announce CCPM on the hub and have TLS on. Such a connection
/// carries only messages; transfer commands on it are refused, and so is an unencrypted connection.
/// </summary>
public sealed class PeerChatManager
{
    /// <summary>
    /// Constructor that stores the connection manager, which opens the connections.
    /// </summary>
    internal PeerChatManager(ConnectionManager connections)
    {
        this._connections = connections;
    }

    /// <summary>
    /// Method that returns the key of a chat: the hub address and the client ID of the user, or the nick when there is none.
    /// </summary>
    public static String MakeKey(IHub hub, HubUser user)
    {
        String userId = user.Cid.Length > 0 ? user.Cid : user.Nick;
        return $"{hub.Address}|{userId}";
    }

    /// <summary>
    /// Method that returns which way messages with the user go, and why they go through the hub.
    /// </summary>
    public (PeerChatState State, String Reason) GetState(IHub hub, HubUser user)
    {
        lock (this._sync)
        {
            (PeerChatState State, String Reason) state = (PeerChatState.Hub, String.Empty);
            bool found = this._states.TryGetValue(MakeKey(hub, user), out state);
            return found ? state : (PeerChatState.Hub, this.GetRefusal(hub, user) ?? String.Empty);
        }
    }

    /// <summary>
    /// Method that asks for a direct connection with the user when both clients support it and none is open or asked for.
    /// After a failed attempt the next one waits two minutes. When the connection does not open within 30 seconds,
    /// messages keep going through the hub.
    /// </summary>
    public async Task OpenAsync(IHub hub, HubUser user)
    {
        String key = MakeKey(hub, user);
        String? refusal = this.GetRefusal(hub, user);
        if (refusal != null)
        {
            this.SetState(key, PeerChatState.Hub, refusal);
            return;
        }
        lock (this._sync)
        {
            DateTime failedAt = DateTime.MinValue;
            bool isWaiting = this._failedAt.TryGetValue(key, out failedAt) && DateTime.Now - failedAt < _retryPause;
            if (this._sessions.ContainsKey(key) || this._connecting.ContainsKey(key) || isWaiting)
            {
                return;
            }
            this._connecting[key] = DateTime.Now;
        }
        this.SetState(key, PeerChatState.Connecting, String.Empty);
        await this._connections.RequestChatConnectionAsync(hub, user).ConfigureAwait(false);
        _ = this.WaitForConnectionAsync(key, user.Nick);
    }

    /// <summary>
    /// Method that sends a private message: over the direct connection when it is open, through the hub otherwise.
    /// It returns true when the message went directly.
    /// </summary>
    public async Task<bool> SendAsync(IHub hub, HubUser user, String text)
    {
        String key = MakeKey(hub, user);
        PeerChatSession? session = null;
        lock (this._sync)
        {
            this._sessions.TryGetValue(key, out session);
        }
        if (session != null)
        {
            try
            {
                await session.SendMessageAsync(text).ConfigureAwait(false);
                return true;
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException or System.Net.Sockets.SocketException)
            {
                AppLog.Info($"The direct private message connection with {user.Nick} failed: {exception.Message}");
                this.RemoveSession(key, session, $"The direct connection with {user.Nick} closed.");
                session.Close();
            }
        }
        await hub.SendPrivateAsync(user, text).ConfigureAwait(false);
        return false;
    }

    /// <summary>
    /// Method that closes the direct connection with the user, for example when the private chat page is closed.
    /// </summary>
    public void Close(IHub hub, HubUser user)
    {
        PeerChatSession? session = null;
        lock (this._sync)
        {
            this._sessions.TryGetValue(MakeKey(hub, user), out session);
        }
        session?.Close();
    }

    /// <summary>
    /// Method that records that an asked connection failed before it opened. Messages then go through the hub, and the next attempt waits two minutes.
    /// </summary>
    internal void ReportFailure(IHub hub, HubUser user, String reason)
    {
        String key = MakeKey(hub, user);
        bool isWaiting;
        lock (this._sync)
        {
            isWaiting = this._connecting.Remove(key) && !this._sessions.ContainsKey(key);
            if (isWaiting)
            {
                this._failedAt[key] = DateTime.Now;
            }
        }
        if (isWaiting)
        {
            AppLog.Info(reason);
            this.SetState(key, PeerChatState.Hub, reason);
        }
    }

    /// <summary>
    /// Method that closes all direct connections when the client stops.
    /// </summary>
    internal void CloseAll()
    {
        List<PeerChatSession> sessions;
        lock (this._sync)
        {
            sessions = [.. this._sessions.Values];
        }
        foreach (PeerChatSession session in sessions)
        {
            session.Close();
        }
    }

    /// <summary>
    /// Method that runs a direct connection after its handshake: it reads messages until the connection closes.
    /// When both clients asked at the same moment, two connections open. Both clients then keep the same one: the connection opened by
    /// the client whose client ID sorts first. When that rule does not decide, because the same client opened both, the first one stays.
    /// </summary>
    internal async Task RunSessionAsync(IHub hub, HubUser user, LineConnection connection, String connectingCid, CancellationToken cancellationToken)
    {
        String key = MakeKey(hub, user);
        PeerChatSession session = new(connection, connectingCid);
        PeerChatSession? replaced = null;
        String ownCid = this._connections.Client.Cid;
        String preferredCid = String.CompareOrdinal(ownCid, user.Cid) < 0 ? ownCid : user.Cid;
        lock (this._sync)
        {
            PeerChatSession? existing = null;
            bool hasExisting = this._sessions.TryGetValue(key, out existing);
            if (hasExisting && existing != null)
            {
                bool isNewPreferred = connectingCid == preferredCid && existing.ConnectingCid != preferredCid;
                if (!isNewPreferred)
                {
                    AppLog.Info($"A second direct private message connection with {user.Nick} is closed, the first one stays");
                    return;
                }
                replaced = existing;
            }
            this._sessions[key] = session;
            this._connecting.Remove(key);
            this._failedAt.Remove(key);
        }
        if (replaced != null)
        {
            AppLog.Info($"A second direct private message connection with {user.Nick} replaces the first one, which is closed");
            replaced.Close();
        }
        AppLog.Info($"Direct private message connection with {user.Nick} opened");
        this.SetState(key, PeerChatState.Direct, String.Empty);
        String reason = $"{user.Nick} closed the direct connection.";
        try
        {
            while (true)
            {
                Byte[]? line = await connection.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line == null)
                {
                    break;
                }
                AdcCommand? command = line.Length == 0 ? null : AdcCommand.Parse(Encoding.UTF8.GetString(line));
                if (command == null)
                {
                    continue;
                }
                String? closeReason = await this.HandleCommandAsync(hub, user, connection, command).ConfigureAwait(false);
                if (closeReason != null)
                {
                    reason = closeReason;
                    break;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException or System.Net.Sockets.SocketException or InvalidDataException)
        {
            reason = $"The direct connection with {user.Nick} closed: {exception.Message}";
        }
        finally
        {
            this.RemoveSession(key, session, reason);
        }
    }

    /// <summary>
    /// Method that handles one command on a direct connection. MSG is a message, PMI with QU1 means the other side closed the chat,
    /// a fatal STA ends the connection, and any other command, for example a transfer command, is refused and ends it.
    /// It returns null while the connection stays open, and the reason shown in the chat when it must close.
    /// </summary>
    private async Task<String?> HandleCommandAsync(IHub hub, HubUser user, LineConnection connection, AdcCommand command)
    {
        if (command.Name == "MSG" && command.Parameters.Count > 0)
        {
            bool isAction = command.Parameters.Skip(1).Contains("ME1");
            ChatMessage message = new()
            {
                Nick = user.Nick,
                Text = command.Parameters[0],
                Kind = isAction ? ChatMessageKind.Action : ChatMessageKind.Chat,
            };
            if (hub is HubBase hubBase)
            {
                hubBase.ReceiveDirectPrivate(user, message);
            }
            return null;
        }
        if (command.Name == "PMI")
        {
            return command.Parameters.Contains("QU1") ? $"{user.Nick} closed the private chat." : null;
        }
        if (command.Name == "STA")
        {
            bool isFatal = command.Parameters.Count > 0 && command.Parameters[0].StartsWith('2');
            String text = command.Parameters.Count > 1 ? command.Parameters[1] : String.Empty;
            return isFatal ? $"{user.Nick} closed the direct connection: {text}." : null;
        }
        AppLog.Info($"{user.Nick} sent {command.Name} on a private message connection, which is refused");
        await connection.SendTextAsync("CSTA 240 Only\\sprivate\\smessages\\sare\\sallowed\\son\\sthis\\sconnection\n", Encoding.UTF8, CancellationToken.None).ConfigureAwait(false);
        return $"{user.Nick} sent a command other than a message on the direct connection, so it was closed.";
    }

    /// <summary>
    /// Method that returns why no direct connection is possible with the user, or null when it is.
    /// </summary>
    private String? GetRefusal(IHub hub, HubUser user)
    {
        if (!hub.IsAdc)
        {
            return "NMDC hubs have no direct private messages.";
        }
        if (!this._connections.Client.AllowPeerChat)
        {
            return "Direct private messages are turned off in Settings, Connection.";
        }
        if (this._connections.Client.TlsIdentity == null)
        {
            return "Direct private messages need encrypted connections, which are turned off in Settings, Transfers.";
        }
        if (!user.SupportsPeerChat || !user.SupportsTls)
        {
            return $"The client of {user.Nick} does not offer direct private messages.";
        }
        return null;
    }

    /// <summary>
    /// Method that waits 30 seconds for an asked connection and sets the state back to the hub when it did not open.
    /// </summary>
    private async Task WaitForConnectionAsync(String key, String nick)
    {
        await Task.Delay(_connectTimeout).ConfigureAwait(false);
        bool hasFailed;
        lock (this._sync)
        {
            hasFailed = this._connecting.Remove(key) && !this._sessions.ContainsKey(key);
            if (hasFailed)
            {
                this._failedAt[key] = DateTime.Now;
            }
        }
        if (hasFailed)
        {
            this.SetState(key, PeerChatState.Hub, $"The direct connection to {nick} did not open within 30 seconds. Their router or firewall may let no connection in.");
        }
    }

    /// <summary>
    /// Method that removes a session when it is still the one stored for the chat, and sets the state back to the hub.
    /// </summary>
    private void RemoveSession(String key, PeerChatSession session, String reason)
    {
        bool isRemoved;
        lock (this._sync)
        {
            PeerChatSession? current = null;
            isRemoved = this._sessions.TryGetValue(key, out current) && current == session && this._sessions.Remove(key);
            if (isRemoved)
            {
                // A new connection right after the other side closed one would often be closed again, so the next attempt waits too.
                this._failedAt[key] = DateTime.Now;
            }
        }
        if (isRemoved)
        {
            this.SetState(key, PeerChatState.Hub, reason);
        }
    }

    /// <summary>
    /// Method that stores the state of a chat and raises StateChanged.
    /// </summary>
    private void SetState(String key, PeerChatState state, String reason)
    {
        lock (this._sync)
        {
            this._states[key] = (state, reason);
        }
        this.StateChanged?.Invoke(this, new PeerChatStateChangedEventArgs(key, state, reason));
    }

    /// <summary>
    /// Event raised when the way messages of a chat go changes. It can come from any thread.
    /// </summary>
    public event EventHandler<PeerChatStateChangedEventArgs>? StateChanged;

    private static readonly TimeSpan _connectTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _retryPause = TimeSpan.FromMinutes(2);
    private readonly ConnectionManager _connections;
    private readonly Lock _sync = new();
    private readonly Dictionary<String, PeerChatSession> _sessions = [];
    private readonly Dictionary<String, DateTime> _connecting = [];
    private readonly Dictionary<String, DateTime> _failedAt = [];
    private readonly Dictionary<String, (PeerChatState State, String Reason)> _states = [];
}
