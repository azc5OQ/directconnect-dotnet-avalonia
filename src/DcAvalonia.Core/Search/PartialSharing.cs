using System.Text;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Hubs.Adc;
using DcAvalonia.Core.Net;
using DcAvalonia.Core.Share;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.Core.Search;

/// <summary>
/// Class that runs partial file sharing, the PSR command known from StrongDC++ and its successors. A user who searches for a file by TTH
/// learns which blocks this client has of that file while it downloads it, and users who answer with their own blocks become partial sources
/// of the download. Partial sources are asked again every five minutes which blocks they have, at most ten per minute.
/// </summary>
public sealed class PartialSharing : IDisposable
{
    /// <summary>
    /// Constructor that subscribes to searches, to PSR commands from hubs and over UDP, and starts the one minute check.
    /// </summary>
    public PartialSharing(HubManager hubs, ShareManager share, Listener listener, DownloadManager downloads, Func<bool> isEnabled)
    {
        this._hubs = hubs;
        this._share = share;
        this._listener = listener;
        this._downloads = downloads;
        this._isEnabled = isEnabled;
        this._hubs.SearchRequested += this.OnSearchRequested;
        this._hubs.PartialResultReceived += this.OnPartialResultReceived;
        this._listener.UdpReceived += this.OnUdpReceived;
        this._timer = new Timer(this.OnTimer, null, _queryCheckInterval, _queryCheckInterval);
    }

    /// <summary>
    /// Method that stops the check and unsubscribes from the events.
    /// </summary>
    public void Dispose()
    {
        this._timer.Dispose();
        this._hubs.SearchRequested -= this.OnSearchRequested;
        this._hubs.PartialResultReceived -= this.OnPartialResultReceived;
        this._listener.UdpReceived -= this.OnUdpReceived;
    }

    /// <summary>
    /// Method that answers a TTH search with the blocks of the file this client is downloading. A file in the share gets
    /// a normal search result instead, so nothing is sent for it here.
    /// </summary>
    private void OnSearchRequested(Object? sender, IncomingSearch search)
    {
        String? tth = search.Query.Tth;
        if (tth == null || !this._isEnabled())
        {
            return;
        }
        if (this._share.Search(search.Query, 1).Count > 0)
        {
            return;
        }
        List<(Int32 Start, Int32 End)>? blocks = this._downloads.GetSharedParts(tth);
        if (blocks == null)
        {
            return;
        }
        HubUser? requester = FindRequester(search);
        String host = search.IsPassive ? String.Empty : search.ReplyHost;
        Int32 port = search.IsPassive ? 0 : search.ReplyPort;
        _ = SendAsync(search.Hub, requester, host, port, tth, blocks, true);
    }

    /// <summary>
    /// Method that takes a PSR command a hub forwarded.
    /// </summary>
    private void OnPartialResultReceived(Object? sender, PartialSearchResult result)
    {
        this.Handle(result);
    }

    /// <summary>
    /// Method that reads a UPSR command that came over UDP. On ADC the client ID names the sender, on NMDC the nick (NI) and the hub (HI).
    /// </summary>
    private void OnUdpReceived(Object? sender, UdpPacketEventArgs packet)
    {
        if (!packet.Data.AsSpan().StartsWith("UPSR "u8))
        {
            return;
        }
        try
        {
            String text = Encoding.UTF8.GetString(packet.Data).TrimEnd('\n');
            AdcCommand? command = AdcCommand.Parse(text);
            (String Tth, List<(Int32 Start, Int32 End)> Blocks, Int32 ReplyPort)? fields = command == null ? null : AdcHub.ReadPartialFields(command);
            if (command == null || fields == null)
            {
                return;
            }
            (IHub? Hub, HubUser? User) found = this.FindSender(command);
            if (found.Hub == null || found.User == null)
            {
                AppLog.Debug($"A partial file result from {packet.Sender} names a user who is on none of the connected hubs");
                return;
            }
            found.Hub.SetUserAddress(found.User, packet.Sender.Address);
            this.Handle(new PartialSearchResult
            {
                Hub = found.Hub,
                User = found.User,
                Tth = fields.Value.Tth,
                Blocks = fields.Value.Blocks,
                SenderHost = packet.Sender.Address.ToString(),
                ReplyPort = fields.Value.ReplyPort,
            });
        }
        catch (Exception exception)
        {
            AppLog.Warn($"Bad partial file result from {packet.Sender}: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that adds the sender as a partial source when the file is queued, and answers with the blocks of this client
    /// when the sender asked for an answer (U4 not 0).
    /// </summary>
    private void Handle(PartialSearchResult result)
    {
        this._downloads.HandlePartialResult(result.Hub, result.User, result.Tth, result.Blocks, result.SenderHost, result.ReplyPort);
        if (result.ReplyPort <= 0 || !this._isEnabled())
        {
            return;
        }
        List<(Int32 Start, Int32 End)>? blocks = this._downloads.GetSharedParts(result.Tth);
        if (blocks == null)
        {
            return;
        }
        // A command over UDP is answered at its address. For a command through the hub the hub picks the way by the mode of the user.
        String host = result.SenderHost;
        Int32 port = host.Length > 0 ? result.ReplyPort : 0;
        _ = SendAsync(result.Hub, result.User, host, port, result.Tth, blocks, false);
    }

    /// <summary>
    /// Method that asks the partial sources that are due which blocks they have, by sending the blocks of this client with a request
    /// for an answer. A source is asked only when this client has blocks to offer, since other clients ignore a PSR without blocks.
    /// </summary>
    private void OnTimer(Object? state)
    {
        try
        {
            if (!this._isEnabled())
            {
                return;
            }
            foreach ((QueueItem Item, QueueSource Source) due in this._downloads.TakePartialQueries(MaxQueriesPerCheck))
            {
                IHub? hub = this._hubs.FindHub(due.Source.HubAddress);
                if (hub == null || hub.State != HubState.Connected)
                {
                    continue;
                }
                HubUser? user = due.Source.Cid.Length > 0 ? hub.FindUserByCid(due.Source.Cid) : hub.FindUserByNick(due.Source.Nick);
                List<(Int32 Start, Int32 End)>? blocks = this._downloads.GetSharedParts(due.Item.Tth);
                if (user == null || blocks == null)
                {
                    continue;
                }
                _ = SendAsync(hub, user, due.Source.PartialHost, due.Source.PartialUdpPort, due.Item.Tth, blocks, true);
            }
        }
        catch (Exception exception)
        {
            AppLog.Error("Asking partial sources for their blocks failed", exception);
        }
    }

    /// <summary>
    /// Method that finds the user who sent a UDP PSR: by client ID on ADC hubs, by nick on the NMDC hub whose address is in HI.
    /// When no NMDC hub has that address, the first NMDC hub with a user of that nick is used.
    /// </summary>
    private (IHub? Hub, HubUser? User) FindSender(AdcCommand command)
    {
        String? nick = command.GetNamed("NI");
        IReadOnlyList<IHub> hubs = this._hubs.GetHubs();
        if (nick == null)
        {
            foreach (IHub hub in hubs.Where(candidate => candidate.IsAdc))
            {
                HubUser? user = hub.FindUserByCid(command.Cid);
                if (user != null)
                {
                    return (hub, user);
                }
            }
            return (null, null);
        }
        String hubEndPoint = command.GetNamed("HI") ?? String.Empty;
        IEnumerable<IHub> nmdcHubs = hubs.Where(candidate => !candidate.IsAdc).OrderByDescending(candidate => candidate.EndPointText == hubEndPoint);
        foreach (IHub hub in nmdcHubs)
        {
            HubUser? user = hub.FindUserByNick(nick);
            if (user != null)
            {
                return (hub, user);
            }
        }
        return (null, null);
    }

    /// <summary>
    /// Method that finds the user who sent a search, or null when the hub does not name the user.
    /// </summary>
    private static HubUser? FindRequester(IncomingSearch search)
    {
        if (search.RequesterSid.Length > 0)
        {
            return search.Hub.GetUsers().FirstOrDefault(user => user.Sid == search.RequesterSid);
        }
        return search.RequesterNick.Length > 0 ? search.Hub.FindUserByNick(search.RequesterNick) : null;
    }

    /// <summary>
    /// Method that sends a PSR and writes a failure to the log.
    /// </summary>
    private static async Task SendAsync(IHub hub, HubUser? user, String host, Int32 port, String tth, List<(Int32 Start, Int32 End)> blocks, bool wantsReply)
    {
        try
        {
            await hub.SendPartialResultAsync(user, host, port, tth, blocks, wantsReply).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            AppLog.Warn($"Sending a partial file result to {user?.Nick ?? host} failed: {exception.Message}");
        }
    }

    /// <summary>
    /// Largest number of partial sources asked for their blocks in one check.
    /// </summary>
    private const Int32 MaxQueriesPerCheck = 10;

    private static readonly TimeSpan _queryCheckInterval = TimeSpan.FromMinutes(1);
    private readonly HubManager _hubs;
    private readonly ShareManager _share;
    private readonly Listener _listener;
    private readonly DownloadManager _downloads;
    private readonly Func<bool> _isEnabled;
    private readonly Timer _timer;
}
