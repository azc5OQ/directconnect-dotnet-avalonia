using System.Globalization;
using System.Net;
using System.Text;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Hubs.Adc;
using DcAvalonia.Core.Net;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that runs one ADC peer connection: the SUP/INF handshake and the GET/SND transfers.
/// The side that created the token downloads, the other side uploads. A connection whose INF carries PM1, or whose token this client
/// created for private messages, carries only private messages (the ADC extension CCPM) and is passed to PeerChatManager.
/// </summary>
internal sealed class AdcPeerSession
{
    /// <summary>
    /// Constructor that stores the connection. Hub, user and token are known for outgoing connections and read from CINF for incoming ones.
    /// </summary>
    public AdcPeerSession(ConnectionManager manager, LineConnection connection, IHub? hub, HubUser? user, String token, bool isIncoming, CancellationToken cancellationToken)
    {
        this._manager = manager;
        this._connection = connection;
        this._hub = hub;
        this._user = user;
        this._token = token;
        this._isIncoming = isIncoming;
        this._cancellationToken = cancellationToken;
    }

    /// <summary>
    /// Method that runs the handshake and then downloads or uploads.
    /// </summary>
    public async Task RunAsync()
    {
        String? sessionKey = null;
        try
        {
            bool status = await this.HandshakeAsync().ConfigureAwait(false);
            if (!status || this._hub == null || this._user == null)
            {
                return;
            }
            if (this._isChat)
            {
                await this.RunChatAsync(this._hub, this._user).ConfigureAwait(false);
                return;
            }
            sessionKey = ConnectionManager.MakeSessionKey(this._hub, this._user, this._isDownload);
            this._manager.RegisterSession(sessionKey);
            PeerTransferHelper.StoreUserAddress(this._connection, this._hub, this._user);
            AppLog.Info($"ADC peer connection with {this._user.Nick}, direction {(this._isDownload ? "download" : "upload")}");
            if (this._isDownload)
            {
                await this.DownloadLoopAsync(this._hub, this._user).ConfigureAwait(false);
                return;
            }
            await this.UploadLoopAsync(this._hub, this._user).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or System.Net.Sockets.SocketException or InvalidDataException or ObjectDisposedException)
        {
            AppLog.Info($"ADC peer connection with {this._user?.Nick} ended: {exception.Message}");
        }
        finally
        {
            if (sessionKey != null)
            {
                this._manager.UnregisterSession(sessionKey);
            }
            await this._connection.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that exchanges CSUP and CINF in the order of the ADC specification: the connecting side sends SUP, the accepting side
    /// answers with SUP, the connecting side sends INF with the token, and the accepting side answers with INF.
    /// It returns false when the connection must close.
    /// </summary>
    private async Task<bool> HandshakeAsync()
    {
        if (!this._isIncoming)
        {
            await this.SendLineAsync(this.SupportsLine).ConfigureAwait(false);
        }
        using CancellationTokenSource infoDelay = CancellationTokenSource.CreateLinkedTokenSource(this._cancellationToken);
        try
        {
            while (true)
            {
                AdcCommand? command = await this.ReadCommandAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
                // The first digit of an STA code is the severity: 0 success, 1 recoverable, 2 fatal. DC++ and the clients built on it
                // send "CSTA 000 RF<hub address>" after SUP on every connection they open, to name the hub the connection belongs to.
                bool isNotice = command != null && command.Name == "STA" && command.Parameters.Count > 0 && !command.Parameters[0].StartsWith('2');
                if (isNotice)
                {
                    AppLog.Debug($"ADC peer handshake: STA {String.Join(' ', command!.Parameters)} from {this._user?.Nick ?? this._connection.RemoteEndPoint?.ToString()}");
                    continue;
                }
                if (command == null || command.Name == "STA")
                {
                    String reason = command == null ? "no command within 30 seconds or the connection closed" : $"the other client sent STA {String.Join(' ', command.Parameters.Take(2))}";
                    AppLog.Info($"ADC peer handshake with {this._user?.Nick ?? this._connection.RemoteEndPoint?.ToString()} ended ({(this._isIncoming ? "accepting" : "connecting")} side): {reason}");
                    this.ReportChatRefusal(command);
                    return false;
                }
                if (command.Name == "SUP")
                {
                    // Every ADC client sends Tiger tree leaves. ZLIG tells that it compresses data when asked.
                    this._features = new PeerFeatures(true, command.Parameters.Contains("ADZLIG"));
                    await this.AnswerSupportsAsync(infoDelay.Token).ConfigureAwait(false);
                    continue;
                }
                if (command.Name != "INF")
                {
                    continue;
                }
                String cid = command.GetNamed("ID") ?? String.Empty;
                // PM1 marks a connection that carries private messages only.
                bool wantsChat = command.GetNamed("PM") == "1";
                if (this._isIncoming)
                {
                    infoDelay.Cancel();
                    bool accepted = this.AcceptIncomingInfo(cid, command.GetNamed("TO") ?? String.Empty, wantsChat)
                        && await this.CheckChatAllowedAsync().ConfigureAwait(false);
                    if (accepted)
                    {
                        await this.SendOwnInfoOnceAsync().ConfigureAwait(false);
                    }
                    return accepted;
                }
                if (this._user != null && cid != this._user.Cid)
                {
                    AppLog.Warn($"Peer CID {cid} does not match the expected CID {this._user.Cid}");
                    return false;
                }
                this._isChat = this._manager.ConsumeChatToken(this._token) || wantsChat;
                this._isDownload = !this._isChat && this._manager.ConsumeDownloadToken(this._token);
                return await this.CheckChatAllowedAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            infoDelay.Cancel();
        }
    }

    /// <summary>
    /// Method that answers the SUP of the other side. The connecting side sends its INF with the token at once.
    /// The accepting side sends its SUP and waits for the INF of the other side. Copies of this client built before this order was
    /// used wait for the INF of the accepting side instead, so the accepting side sends its INF after 5 seconds without one.
    /// </summary>
    private async Task AnswerSupportsAsync(CancellationToken delayToken)
    {
        if (!this._isIncoming)
        {
            String chat = this._manager.IsChatToken(this._token) ? " PM1" : String.Empty;
            await this.SendLineAsync($"CINF ID{this._manager.Client.Cid} TO{AdcCommand.Escape(this._token)}{chat}").ConfigureAwait(false);
            return;
        }
        await this.SendLineAsync(this.SupportsLine).ConfigureAwait(false);
        _ = this.SendOwnInfoAfterDelayAsync(delayToken);
    }

    /// <summary>
    /// Method that sends the INF of the accepting side after 5 seconds, unless the INF of the other side arrived first.
    /// </summary>
    private async Task SendOwnInfoAfterDelayAsync(CancellationToken delayToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), delayToken).ConfigureAwait(false);
            await this.SendOwnInfoOnceAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or ObjectDisposedException or System.Net.Sockets.SocketException)
        {
            // The INF of the other side arrived, or the connection closed. Nothing is sent in either case.
        }
    }

    /// <summary>
    /// Method that sends the INF of the accepting side, with PM1 for a private message connection. It sends nothing when the INF was already sent.
    /// </summary>
    private async Task SendOwnInfoOnceAsync()
    {
        bool isFirst = Interlocked.Exchange(ref this._infoSent, 1) == 0;
        if (isFirst)
        {
            String chat = this._isChat ? " PM1" : String.Empty;
            await this.SendLineAsync($"CINF ID{this._manager.Client.Cid}{chat}").ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that returns false for a private message connection that is not encrypted, or when direct private messages are turned off.
    /// It then sends a fatal STA, so the other side knows why the connection closes. Other connections always pass.
    /// </summary>
    private async Task<bool> CheckChatAllowedAsync()
    {
        if (!this._isChat)
        {
            return true;
        }
        String? refusal = null;
        if (!this._connection.IsSecure)
        {
            refusal = "Private messages need an encrypted connection";
        }
        else if (!this._manager.Client.AllowPeerChat)
        {
            refusal = "Direct private messages are turned off";
        }
        if (refusal == null)
        {
            return true;
        }
        AppLog.Info($"Private message connection with {this._user?.Nick} refused: {refusal}");
        await this.SendLineAsync($"CSTA 240 {AdcCommand.Escape(refusal)}").ConfigureAwait(false);
        return false;
    }

    /// <summary>
    /// Method that tells PeerChatManager that the other client ended the handshake of a private message connection this client asked for,
    /// so messages go through the hub at once instead of after the wait for the connection.
    /// </summary>
    private void ReportChatRefusal(AdcCommand? command)
    {
        bool isChat = !this._isIncoming && this._hub != null && this._user != null && this._manager.ConsumeChatToken(this._token);
        if (!isChat)
        {
            return;
        }
        String text = command != null && command.Parameters.Count > 1 ? command.Parameters[1] : "the connection closed";
        this._manager.PeerChats.ReportFailure(this._hub!, this._user!, $"{this._user!.Nick} refused the direct connection: {text}.");
    }

    /// <summary>
    /// Method that hands a private message connection to PeerChatManager, which reads messages until the connection closes.
    /// </summary>
    private Task RunChatAsync(IHub hub, HubUser user)
    {
        AppLog.Info($"ADC peer connection with {user.Nick} for private messages");
        String connectingCid = this._isIncoming ? user.Cid : this._manager.Client.Cid;
        return this._manager.PeerChats.RunSessionAsync(hub, user, this._connection, connectingCid, this._cancellationToken);
    }

    /// <summary>
    /// Method that finds the user of an incoming connection by CID and decides the direction from the token.
    /// </summary>
    private bool AcceptIncomingInfo(String cid, String token, bool wantsChat)
    {
        (IHub? Hub, HubUser? User) found = this._manager.FindAdcUser(cid);
        if (found.Hub == null || found.User == null)
        {
            AppLog.Info($"Incoming ADC connection from unknown CID {cid}");
            return false;
        }

        // On an encrypted connection the certificate must be the one whose keyprint the user announced on the hub.
        // A different certificate means that another client uses the CID of that user.
        String? keyprint = this._connection.RemoteKeyprint;
        bool isOtherCertificate = this._connection.IsSecure && keyprint != null && found.User.Keyprint.Length > 0
            && !String.Equals(keyprint, found.User.Keyprint, StringComparison.OrdinalIgnoreCase);
        if (isOtherCertificate)
        {
            AppLog.Warn($"Incoming ADC connection with the CID of {found.User.Nick} presented another certificate than the user announced, the connection is closed");
            return false;
        }
        this._hub = found.Hub;
        this._user = found.User;
        this._token = token;
        this._isChat = this._manager.ConsumeChatToken(token) || wantsChat;
        this._isDownload = !this._isChat && this._manager.ConsumeDownloadToken(token);
        return true;
    }

    /// <summary>
    /// Method that requests queued files one by one and receives them.
    /// </summary>
    private async Task DownloadLoopAsync(IHub hub, HubUser user)
    {
        while (true)
        {
            DownloadRequest? request = await this._manager.Downloads.GetNextRequestAsync(hub, user, this._features, this._cancellationToken).ConfigureAwait(false);
            if (request == null)
            {
                return;
            }
            bool continueLoop = false;
            try
            {
                continueLoop = await this.RunRequestAsync(request, hub, user).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                // The download manager ignores a second result, so this only ends a request that has no result yet.
                await this._manager.Downloads.CompleteAsync(request, false, PeerTransferHelper.DescribeFailure(exception), false).ConfigureAwait(false);
                throw;
            }
            if (!continueLoop)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Method that sends one request and receives its answer. It returns false when the connection should close.
    /// </summary>
    private async Task<bool> RunRequestAsync(DownloadRequest request, IHub hub, HubUser user)
    {
        if (request.Length == 0)
        {
            await this._manager.Downloads.CompleteAsync(request, true, String.Empty, false).ConfigureAwait(false);
            return true;
        }
        String identifier = AdcCommand.Escape(request.Identifier);
        String flags = request.Compress ? " ZL1" : String.Empty;
        String line = $"CGET {request.Type} {identifier} {request.StartOffset} {request.Length}{flags}";
        AppLog.Debug($"ADC peer {user.Nick} >> {line}", LogCategory.Protocol);
        await this.SendLineAsync(line).ConfigureAwait(false);
        AdcCommand? reply = await this.ReadCommandAsync(TimeSpan.FromSeconds(60)).ConfigureAwait(false);
        if (reply == null)
        {
            AppLog.Info($"ADC peer {user.Nick} closed the connection after the request {line}");
            await this._manager.Downloads.CompleteAsync(request, false, "The connection closed.", false).ConfigureAwait(false);
            return false;
        }
        String replyText = reply.ToString();
        AppLog.Debug($"ADC peer {user.Nick} << {(replyText.Length > 200 ? replyText[..200] : replyText)}", LogCategory.Protocol);
        return await this.HandleDownloadReplyAsync(request, reply, hub, user).ConfigureAwait(false);
    }

    /// <summary>
    /// Method that handles the reply to CGET. It returns false when the connection should close.
    /// </summary>
    private async Task<bool> HandleDownloadReplyAsync(DownloadRequest request, AdcCommand reply, IHub hub, HubUser user)
    {
        if (reply.Name == "SND" && reply.Parameters.Count >= 4)
        {
            Int64 byteCount = 0;
            Int64.TryParse(reply.Parameters[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out byteCount);

            // The other client names ZL1 only when it compressed the data. It may send the data as it is although ZL1 was asked for.
            bool isCompressed = reply.Parameters.Skip(4).Contains("ZL1");
            await PeerTransferHelper.ReceiveAsync(this._connection, request, byteCount, isCompressed, this._manager, hub, user, this._cancellationToken).ConfigureAwait(false);
            await this._manager.Downloads.CompleteAsync(request, true, String.Empty, false).ConfigureAwait(false);
            return true;
        }
        if (reply.Name != "STA" || reply.Parameters.Count == 0)
        {
            await this._manager.Downloads.CompleteAsync(request, false, $"Unexpected reply: {reply}", false).ConfigureAwait(false);
            return false;
        }
        String code = reply.Parameters[0];
        String message = reply.Parameters.Count > 1 ? reply.Parameters[1] : code;
        bool lacksFile = code.EndsWith("51", StringComparison.Ordinal);
        if (request.Kind == DownloadRequestKind.TreeLeaves && lacksFile)
        {
            // The other client has no leaf hashes for the file. The connection stays open and the blocks are requested without them.
            await this._manager.Downloads.CompleteAsync(request, false, message, true).ConfigureAwait(false);
            return true;
        }
        bool slotsFull = code.EndsWith("53", StringComparison.Ordinal);
        if (slotsFull)
        {
            await this._manager.Downloads.CompleteAsync(request, false, "The user has no free slots.", false).ConfigureAwait(false);
            return false;
        }
        // Other codes are refusals, for example a ban for too small a share. The user stays a source and the text is shown in the queue.
        String shown = lacksFile ? message : $"{user.Nick} refused the request: {message}";
        await this._manager.Downloads.CompleteAsync(request, false, shown, lacksFile).ConfigureAwait(false);
        return lacksFile;
    }

    /// <summary>
    /// Method that serves CGET requests until the remote side closes the connection.
    /// </summary>
    private async Task UploadLoopAsync(IHub hub, HubUser user)
    {
        bool hasSlot = false;
        try
        {
            while (true)
            {
                AdcCommand? command = await this.ReadCommandAsync(TimeSpan.FromMinutes(3)).ConfigureAwait(false);
                if (command == null)
                {
                    return;
                }
                if (command.Name != "GET")
                {
                    continue;
                }
                if (command.Parameters.Count < 4)
                {
                    await this.SendLineAsync("CSTA 140 Invalid\\srequest").ConfigureAwait(false);
                    continue;
                }
                String type = command.Parameters[0];
                String identifier = command.Parameters[1];
                Int64 start = 0;
                Int64 length = -1;
                Int64.TryParse(command.Parameters[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out start);
                Int64.TryParse(command.Parameters[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out length);
                IPAddress? address = PeerTransferHelper.GetAddress(this._connection);
                UploadResult? refusal = this._manager.Uploads.CheckAccess(hub, user, address, identifier);
                if (refusal != null)
                {
                    // The other client sees an unavailable file, so it drops this source and does not ask again.
                    this._manager.Uploads.RecordRefused(hub, user, address, type, identifier, null, refusal.Value);
                    await this.SendLineAsync("CSTA 151 File\\snot\\savailable").ConfigureAwait(false);
                    if (refusal is UploadResult.Blocked or UploadResult.NotAllowed)
                    {
                        return;
                    }
                    continue;
                }
                bool recursive = command.Parameters.Skip(4).Contains("RE1");
                using UploadSource? source = this._manager.Uploads.Open(type, identifier, start, length, recursive);
                if (source == null)
                {
                    this._manager.Uploads.RecordRefused(hub, user, PeerTransferHelper.GetAddress(this._connection), type, identifier, null, UploadResult.NotShared);
                    await this.SendLineAsync("CSTA 151 File\\snot\\savailable").ConfigureAwait(false);
                    continue;
                }
                if (source.NeedsSlot && !hasSlot)
                {
                    hasSlot = this._manager.Uploads.TryAcquireSlot();
                }
                if (source.NeedsSlot && !hasSlot)
                {
                    this._manager.Uploads.RecordRefused(hub, user, PeerTransferHelper.GetAddress(this._connection), type, identifier, source, UploadResult.NoFreeSlot);
                    await this.SendLineAsync("CSTA 153 Slots\\sfull").ConfigureAwait(false);
                    return;
                }
                bool compress = this._manager.Client.CompressTransfers && command.Parameters.Skip(4).Contains("ZL1");
                String flags = compress ? " ZL1" : String.Empty;
                await this.SendLineAsync($"CSND {type} {AdcCommand.Escape(identifier)} {source.StartOffset} {source.Length}{flags}").ConfigureAwait(false);
                await PeerTransferHelper.SendAsync(this._connection, source, compress, this._manager.Transfers, this._manager.Uploads, hub, user, identifier, this._cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            if (hasSlot)
            {
                this._manager.Uploads.ReleaseSlot();
            }
        }
    }

    /// <summary>
    /// Method that reads the next non-empty line and parses it. It returns null when the connection closed.
    /// </summary>
    private async Task<AdcCommand?> ReadCommandAsync(TimeSpan timeout)
    {
        while (true)
        {
            Byte[]? line = await this._connection.ReadLineAsync(timeout, this._cancellationToken).ConfigureAwait(false);
            if (line == null)
            {
                return null;
            }
            if (line.Length == 0)
            {
                continue;
            }
            String text = Encoding.UTF8.GetString(line);
            AdcCommand? command = AdcCommand.Parse(text);
            if (command != null)
            {
                return command;
            }
        }
    }

    /// <summary>
    /// Method that sends one ADC line.
    /// </summary>
    private Task SendLineAsync(String text)
    {
        return this._connection.SendTextAsync($"{text}\n", Encoding.UTF8, this._cancellationToken);
    }

    /// <summary>
    /// CSUP line of this client: the base protocol, Tiger hashes, bzip2 file lists and, when the setting is on, zlib compression.
    /// </summary>
    private String SupportsLine => this._manager.Client.CompressTransfers ? "CSUP ADBASE ADTIGR ADBZIP ADZLIG" : "CSUP ADBASE ADTIGR ADBZIP";

    private readonly ConnectionManager _manager;
    private readonly LineConnection _connection;
    private readonly bool _isIncoming;
    private readonly CancellationToken _cancellationToken;
    private IHub? _hub;
    private HubUser? _user;
    private String _token;
    private bool _isDownload;
    private bool _isChat;
    private PeerFeatures _features = new(true, false);
    private Int32 _infoSent;
}
