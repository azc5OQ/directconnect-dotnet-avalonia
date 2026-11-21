using System.Globalization;
using System.Net;
using System.Text;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Hubs.Adc;
using DcAvalonia.Core.Hubs.Nmdc;
using DcAvalonia.Core.Net;

namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that runs one NMDC peer connection: the $MyNick/$Lock handshake, the direction choice and the $ADCGET transfers.
/// </summary>
internal sealed class NmdcPeerSession
{
    /// <summary>
    /// Constructor that stores the connection. The hub is known for outgoing connections and found from $MyNick for incoming ones.
    /// </summary>
    public NmdcPeerSession(ConnectionManager manager, LineConnection connection, IHub? hub, bool isIncoming, CancellationToken cancellationToken)
    {
        this._manager = manager;
        this._connection = connection;
        this._hub = hub;
        this._isIncoming = isIncoming;
        this._cancellationToken = cancellationToken;
        this._encoding = hub?.Encoding ?? manager.DefaultNmdcEncoding;
        this._number = Random.Shared.Next(1, 32767);
    }

    /// <summary>
    /// Method that runs the handshake and then downloads or uploads until there is nothing left to do.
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
            sessionKey = ConnectionManager.MakeSessionKey(this._hub, this._user, this._isDownload);
            this._manager.RegisterSession(sessionKey);
            PeerTransferHelper.StoreUserAddress(this._connection, this._hub, this._user);
            AppLog.Info($"NMDC peer connection with {this._user.Nick}, direction {(this._isDownload ? "download" : "upload")}");
            if (this._isDownload)
            {
                await this.DownloadLoopAsync(this._hub, this._user).ConfigureAwait(false);
                return;
            }
            await this.UploadLoopAsync(this._hub, this._user).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or System.Net.Sockets.SocketException or InvalidDataException or ObjectDisposedException)
        {
            AppLog.Info($"NMDC peer connection with {this._remoteNick} ended: {exception.Message}");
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
    /// Method that exchanges $MyNick, $Lock, $Supports, $Direction and $Key. It returns false when the connection must close.
    /// </summary>
    private async Task<bool> HandshakeAsync()
    {
        if (!this._isIncoming && this._hub != null)
        {
            await this.SendTextAsync($"$MyNick {this._hub.OwnNick}|$Lock {NmdcLockKey.ClientLock} Pk={this.Pk}|").ConfigureAwait(false);
        }
        Byte[] remoteLock = [];
        String remoteDirection = String.Empty;
        Int32 remoteNumber = 0;
        while (true)
        {
            Byte[]? line = await this._connection.ReadLineAsync(TimeSpan.FromSeconds(30), this._cancellationToken).ConfigureAwait(false);
            if (line == null)
            {
                return false;
            }
            if (line.Length == 0)
            {
                continue;
            }
            bool isLock = line.AsSpan().StartsWith("$Lock "u8);
            if (isLock)
            {
                remoteLock = NmdcLockKey.ExtractLock(line);
                // A lock that starts with EXTENDEDPROTOCOL marks a client that reads $Supports. Pk= names the program of the other side.
                this._isExtended = remoteLock.AsSpan().StartsWith("EXTENDEDPROTOCOL"u8);
                String lockText = this._encoding.GetString(line);
                Int32 pkStart = lockText.IndexOf(" Pk=", StringComparison.Ordinal);
                this._remotePk = pkStart < 0 ? String.Empty : lockText.Substring(pkStart + 4);
                if (!this._isIncoming)
                {
                    continue;
                }
                bool replied = await this.SendIncomingReplyAsync(remoteLock).ConfigureAwait(false);
                if (!replied)
                {
                    return false;
                }
                continue;
            }
            String text = this._encoding.GetString(line);
            bool isNick = text.StartsWith("$MyNick ", StringComparison.Ordinal);
            if (isNick)
            {
                bool known = this.AcceptRemoteNick(text.Substring(8));
                if (!known)
                {
                    return false;
                }
                continue;
            }
            bool isSupports = text.StartsWith("$Supports ", StringComparison.Ordinal);
            if (isSupports)
            {
                // TTHL tells that the client sends Tiger tree leaves, ZLIG that it compresses data when asked.
                String[] names = text.Substring(10).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                this._features = new PeerFeatures(names.Contains("TTHL"), names.Contains("ZLIG"));
                this._remoteSupports = names;
                continue;
            }
            bool isDirection = text.StartsWith("$Direction ", StringComparison.Ordinal);
            if (isDirection)
            {
                String[] parts = text.Substring(11).Split(' ');
                remoteDirection = parts[0];
                Int32.TryParse(parts.Length > 1 ? parts[1] : "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out remoteNumber);
                continue;
            }
            bool isKey = text.StartsWith("$Key ", StringComparison.Ordinal);
            if (isKey)
            {
                AppLog.Info($"NMDC peer {this._remoteNick}: Pk={this._remotePk}, extended {this._isExtended}, supports {String.Join(' ', this._remoteSupports)}");
                break;
            }
            bool isError = text.StartsWith("$Error", StringComparison.Ordinal) || text.StartsWith("$MaxedOut", StringComparison.Ordinal);
            if (isError)
            {
                return false;
            }
        }
        if (!this._isIncoming)
        {
            this._wantsDownload = this.ComputeWantsDownload();
            String supports = this._isExtended ? this.SupportsLine : String.Empty;
            await this.SendTextAsync($"{supports}$Direction {this.DirectionText} {this._number}|").ConfigureAwait(false);
            await this.SendKeyAsync(remoteLock).ConfigureAwait(false);
        }
        bool? isDownload = ResolveDirection(this._wantsDownload, remoteDirection == "Download", this._number, remoteNumber);
        if (isDownload == null)
        {
            return false;
        }
        this._isDownload = isDownload.Value;
        return true;
    }

    /// <summary>
    /// Method that stores the remote nick and, for incoming connections, finds the hub the user is on.
    /// </summary>
    private bool AcceptRemoteNick(String nick)
    {
        this._remoteNick = nick;
        if (this._hub == null)
        {
            this._hub = this._manager.FindNmdcHubForNick(nick);
        }
        if (this._hub == null)
        {
            AppLog.Info($"Incoming NMDC connection from unknown nick {nick}");
            return false;
        }
        this._encoding = this._hub.Encoding;
        this._user = this._hub.FindUserByNick(nick) ?? new HubUser { Key = nick, Nick = nick, };
        return true;
    }

    /// <summary>
    /// Method that answers the remote $MyNick and $Lock on an incoming connection.
    /// </summary>
    private async Task<bool> SendIncomingReplyAsync(Byte[] remoteLock)
    {
        if (this._hub == null)
        {
            return false;
        }
        this._wantsDownload = this.ComputeWantsDownload();
        // $Supports goes only to a client whose lock starts with EXTENDEDPROTOCOL; older clients do not know the command.
        String supports = this._isExtended ? this.SupportsLine : String.Empty;
        String opening = $"$MyNick {this._hub.OwnNick}|$Lock {NmdcLockKey.ClientLock} Pk={this.Pk}|{supports}$Direction {this.DirectionText} {this._number}|";
        await this.SendTextAsync(opening).ConfigureAwait(false);
        await this.SendKeyAsync(remoteLock).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Method that sends the $Key answer for the remote lock.
    /// </summary>
    private async Task SendKeyAsync(Byte[] remoteLock)
    {
        Byte[] key = NmdcLockKey.ComputeKey(remoteLock);
        Byte[] data = [.. "$Key "u8.ToArray(), .. key, (Byte)'|'];
        await this._connection.SendAsync(data, this._cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Method that checks whether the queue has something to download from the remote user.
    /// </summary>
    private bool ComputeWantsDownload()
    {
        if (this._hub == null || this._user == null)
        {
            return false;
        }
        return this._manager.Downloads.HasPendingFor(this._hub, this._user);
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
        String line = $"$ADCGET {request.Type} {identifier} {request.StartOffset} {request.Length}{flags}";
        AppLog.Debug($"NMDC peer {this._remoteNick} >> {line}", LogCategory.Protocol);
        await this.SendUtf8Async($"{line}|").ConfigureAwait(false);
        Byte[]? reply = await this._connection.ReadLineAsync(TimeSpan.FromSeconds(60), this._cancellationToken).ConfigureAwait(false);
        if (reply == null)
        {
            AppLog.Info($"NMDC peer {this._remoteNick} closed the connection after the request {line}");
            await this._manager.Downloads.CompleteAsync(request, false, "The connection closed.", false).ConfigureAwait(false);
            return false;
        }
        String text = DecodeLine(reply, this._encoding);
        AppLog.Debug($"NMDC peer {this._remoteNick} << {(text.Length > 200 ? text[..200] : text)}", LogCategory.Protocol);
        return await this.HandleDownloadReplyAsync(request, text, hub, user).ConfigureAwait(false);
    }

    /// <summary>
    /// Method that handles the reply to $ADCGET. It returns false when the connection should close.
    /// </summary>
    private async Task<bool> HandleDownloadReplyAsync(DownloadRequest request, String text, IHub hub, HubUser user)
    {
        bool isSend = text.StartsWith("$ADCSND ", StringComparison.Ordinal);
        if (isSend)
        {
            // The line is "$ADCSND type identifier start bytes", followed by ZL1 when the other client compressed the data.
            String[] parts = text.Split(' ');
            if (parts.Length < 5)
            {
                await this._manager.Downloads.CompleteAsync(request, false, $"Unexpected reply: {text}", false).ConfigureAwait(false);
                return false;
            }
            Int64 byteCount = 0;
            Int64.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out byteCount);
            bool isCompressed = parts.Skip(5).Contains("ZL1");
            await PeerTransferHelper.ReceiveAsync(this._connection, request, byteCount, isCompressed, this._manager, hub, user, this._cancellationToken).ConfigureAwait(false);
            await this._manager.Downloads.CompleteAsync(request, true, String.Empty, false).ConfigureAwait(false);
            return true;
        }
        bool isMaxedOut = text.StartsWith("$MaxedOut", StringComparison.Ordinal);
        if (isMaxedOut)
        {
            await this._manager.Downloads.CompleteAsync(request, false, "The user has no free slots.", false).ConfigureAwait(false);
            return false;
        }
        bool isError = text.StartsWith("$Error", StringComparison.Ordinal);
        if (isError)
        {
            // DC++ answers a missing file with "$Error File Not Available"; the connection then goes on with the next request.
            // Any other text is a refusal, for example "BAN for Share < 20 Gb" from clients that upload only to users who share enough.
            // The user stays a source, the text is shown in the queue, and the connection closes.
            String message = text.Length > 7 ? text.Substring(7) : "Error";
            bool isNotAvailable = message.Contains("not available", StringComparison.OrdinalIgnoreCase);
            String shown = isNotAvailable ? message : $"{this._remoteNick} refused the request: {message}";
            await this._manager.Downloads.CompleteAsync(request, false, shown, isNotAvailable).ConfigureAwait(false);
            return isNotAvailable;
        }
        await this._manager.Downloads.CompleteAsync(request, false, $"Unexpected reply: {text}", false).ConfigureAwait(false);
        return false;
    }

    /// <summary>
    /// Method that serves $ADCGET requests until the remote side closes the connection.
    /// </summary>
    private async Task UploadLoopAsync(IHub hub, HubUser user)
    {
        bool hasSlot = false;
        try
        {
            while (true)
            {
                Byte[]? line = await this._connection.ReadLineAsync(TimeSpan.FromMinutes(3), this._cancellationToken).ConfigureAwait(false);
                if (line == null)
                {
                    return;
                }
                if (line.Length == 0)
                {
                    continue;
                }
                String text = DecodeLine(line, this._encoding);
                bool isGet = text.StartsWith("$ADCGET ", StringComparison.Ordinal);
                if (!isGet)
                {
                    bool isLegacyGet = text.StartsWith("$Get", StringComparison.Ordinal) || text.StartsWith("$UGet", StringComparison.Ordinal);
                    if (isLegacyGet)
                    {
                        await this.SendTextAsync("$Error File Not Available|").ConfigureAwait(false);
                    }
                    continue;
                }
                String[] parts = text.Substring(8).Split(' ');
                if (parts.Length < 4)
                {
                    await this.SendTextAsync("$Error Invalid request|").ConfigureAwait(false);
                    continue;
                }
                Int64 start = 0;
                Int64 length = -1;
                Int64.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out start);
                Int64.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out length);
                String identifier = AdcCommand.Unescape(parts[1]);
                IPAddress? address = PeerTransferHelper.GetAddress(this._connection);
                UploadResult? refusal = this._manager.Uploads.CheckAccess(hub, user, address, identifier);
                if (refusal != null)
                {
                    // The other client sees an unavailable file, so it drops this source and does not ask again.
                    this._manager.Uploads.RecordRefused(hub, user, address, parts[0], identifier, null, refusal.Value);
                    await this.SendTextAsync("$Error File Not Available|").ConfigureAwait(false);
                    if (refusal is UploadResult.Blocked or UploadResult.NotAllowed)
                    {
                        return;
                    }
                    continue;
                }
                bool recursive = parts.Skip(4).Contains("RE1");
                using UploadSource? source = this._manager.Uploads.Open(parts[0], identifier, start, length, recursive);
                if (source == null)
                {
                    this._manager.Uploads.RecordRefused(hub, user, PeerTransferHelper.GetAddress(this._connection), parts[0], identifier, null, UploadResult.NotShared);
                    await this.SendTextAsync("$Error File Not Available|").ConfigureAwait(false);
                    continue;
                }
                if (source.NeedsSlot && !hasSlot)
                {
                    hasSlot = this._manager.Uploads.TryAcquireSlot();
                }
                if (source.NeedsSlot && !hasSlot)
                {
                    this._manager.Uploads.RecordRefused(hub, user, PeerTransferHelper.GetAddress(this._connection), parts[0], identifier, source, UploadResult.NoFreeSlot);
                    await this.SendTextAsync("$MaxedOut|").ConfigureAwait(false);
                    return;
                }
                bool compress = this._manager.Client.CompressTransfers && parts.Skip(4).Contains("ZL1");
                String flags = compress ? " ZL1" : String.Empty;
                await this.SendUtf8Async($"$ADCSND {parts[0]} {parts[1]} {source.StartOffset} {source.Length}{flags}|").ConfigureAwait(false);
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
    /// Method that encodes and sends text in the hub encoding.
    /// </summary>
    private Task SendTextAsync(String text)
    {
        return this._connection.SendTextAsync(text, this._encoding, this._cancellationToken);
    }

    /// <summary>
    /// Method that sends text in UTF-8. $ADCGET and $ADCSND carry their parameters in UTF-8 whatever the hub encoding is.
    /// </summary>
    private Task SendUtf8Async(String text)
    {
        return this._connection.SendTextAsync(text, Encoding.UTF8, this._cancellationToken);
    }

    /// <summary>
    /// Method that decodes a line of a peer connection: as UTF-8 when the bytes are valid UTF-8, otherwise in the hub encoding.
    /// $ADCGET and $ADCSND are UTF-8 by definition, and some clients such as FlylinkDC++ also send the text of $Error in UTF-8,
    /// while older clients use the hub encoding. Text in a single-byte encoding such as windows-1251 is almost never valid UTF-8,
    /// so the two cases are told apart this way. ASCII reads the same in both.
    /// </summary>
    internal static String DecodeLine(Byte[] line, Encoding hubEncoding)
    {
        try
        {
            return _strictUtf8.GetString(line);
        }
        catch (DecoderFallbackException)
        {
            return hubEncoding.GetString(line);
        }
    }

    /// <summary>
    /// Method that decides who downloads. When both sides want to download, the higher random number wins.
    /// It returns null when nobody can download.
    /// </summary>
    private static bool? ResolveDirection(bool localWantsDownload, bool remoteWantsDownload, Int32 localNumber, Int32 remoteNumber)
    {
        if (localWantsDownload && remoteWantsDownload)
        {
            if (localNumber == remoteNumber)
            {
                return null;
            }
            return localNumber > remoteNumber;
        }
        if (localWantsDownload)
        {
            return true;
        }
        if (remoteWantsDownload)
        {
            return false;
        }
        return null;
    }

    /// <summary>
    /// Pk value sent after the lock.
    /// </summary>
    private String Pk => $"{this._manager.Client.ClientTag}{this._manager.Client.ClientVersion}";

    /// <summary>
    /// Direction this side asks for.
    /// </summary>
    private String DirectionText => this._wantsDownload ? "Download" : "Upload";

    /// <summary>
    /// $Supports line of this client. ZLIG is named only while compressed transfers are turned on.
    /// </summary>
    private String SupportsLine => this._manager.Client.CompressTransfers ? "$Supports MiniSlots XmlBZList ADCGet TTHL TTHF ZLIG|" : "$Supports MiniSlots XmlBZList ADCGet TTHL TTHF|";

    private readonly ConnectionManager _manager;
    private readonly LineConnection _connection;
    private readonly bool _isIncoming;
    private readonly CancellationToken _cancellationToken;
    private readonly Int32 _number;
    private IHub? _hub;
    private HubUser? _user;
    private static readonly UTF8Encoding _strictUtf8 = new(false, true);
    private Encoding _encoding;
    private String _remoteNick = String.Empty;
    private bool _wantsDownload;
    private bool _isDownload;
    private PeerFeatures _features = new(false, false);
    private bool _isExtended;
    private String _remotePk = String.Empty;
    private String[] _remoteSupports = [];
}
