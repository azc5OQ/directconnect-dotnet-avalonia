using System.Net;
using System.Text;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;
using DcAvalonia.Core.Hubs.Adc;
using DcAvalonia.Core.Hubs.Nmdc;
using DcAvalonia.Core.Net;
using DcAvalonia.Core.Settings;
using DcAvalonia.Core.Share;

namespace DcAvalonia.Core.Search;

/// <summary>
/// Class that sends searches, routes results to the searches they belong to and answers searches from other users.
/// </summary>
public sealed class SearchManager : IDisposable
{
    /// <summary>
    /// Constructor that subscribes to hub searches, hub results and UDP results. The settings are read at each use, so a change
    /// applies to the next search.
    /// </summary>
    public SearchManager(HubManager hubs, ShareManager share, Listener listener, Func<AppSettings> settings)
    {
        this._hubs = hubs;
        this._share = share;
        this._listener = listener;
        this._settings = settings;
        this._hubs.SearchRequested += this.OnSearchRequested;
        this._hubs.SearchResultReceived += this.OnHubResult;
        this._listener.UdpReceived += this.OnUdpReceived;
    }

    /// <summary>
    /// Method that sends a search to all connected hubs and starts routing its results.
    /// </summary>
    public async Task SearchAsync(SearchQuery query)
    {
        lock (this._activeSearches)
        {
            this._activeSearches.Add(query);
        }
        AppLog.Info($"Search '{query.DisplayText}' type {query.FileType} token {query.Token}");
        await this._hubs.SearchAllAsync(query).ConfigureAwait(false);
    }

    /// <summary>
    /// Method that stops routing results to a search.
    /// </summary>
    public void Stop(SearchQuery query)
    {
        lock (this._activeSearches)
        {
            this._activeSearches.Remove(query);
        }
    }

    /// <summary>
    /// Method that unsubscribes from the events.
    /// </summary>
    public void Dispose()
    {
        this._hubs.SearchRequested -= this.OnSearchRequested;
        this._hubs.SearchResultReceived -= this.OnHubResult;
        this._listener.UdpReceived -= this.OnUdpReceived;
    }

    /// <summary>
    /// Method that answers a search from another user with matches from the share, at most as many as the settings allow for a
    /// user in that mode.
    /// </summary>
    private void OnSearchRequested(Object? sender, IncomingSearch search)
    {
        AppSettings settings = this._settings();
        Int32 limit = search.IsPassive
            ? Math.Clamp(settings.SearchResultsForPassiveUsers, 1, MaxResultsForPassiveUsers)
            : Math.Clamp(settings.SearchResultsForActiveUsers, 1, MaxResultsForActiveUsers);
        List<ShareMatch> matches = this._share.Search(search.Query, limit);
        if (matches.Count == 0)
        {
            return;
        }
        _ = search.Hub.SendSearchResultsAsync(search, matches);
    }

    /// <summary>
    /// Method that routes a result that came through a hub.
    /// </summary>
    private void OnHubResult(Object? sender, SearchResult result)
    {
        this.Route(result);
    }

    /// <summary>
    /// Method that parses an NMDC $SR or ADC URES packet and routes the result.
    /// </summary>
    private void OnUdpReceived(Object? sender, UdpPacketEventArgs packet)
    {
        try
        {
            bool isNmdc = packet.Data.AsSpan().StartsWith("$SR "u8);
            if (isNmdc)
            {
                this.HandleNmdcPacket(packet.Data, packet.Sender.Address);
                return;
            }
            bool isAdc = packet.Data.AsSpan().StartsWith("URES "u8);
            if (isAdc)
            {
                this.HandleAdcPacket(packet.Data, packet.Sender.Address);
            }
        }
        catch (Exception exception)
        {
            AppLog.Warn($"Bad UDP packet from {packet.Sender}: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that reads an NMDC result packet. The nick tells which hub the user is on.
    /// The packet is decoded with automatic detection when the setting is "auto", since the hub is not known yet.
    /// </summary>
    private void HandleNmdcPacket(Byte[] data, IPAddress sender)
    {
        NmdcTextCodec codec = new(this._settings().NmdcEncoding);
        String text = codec.Decode(data).TrimEnd('|');
        String hubEndPoint = String.Empty;
        SearchResult? result = NmdcSearchParser.ParseResult(text, out hubEndPoint);
        if (result == null)
        {
            return;
        }
        result.Hub = this._hubs.GetHubs()
            .Where(hub => !hub.IsAdc)
            .FirstOrDefault(hub => hub.FindUserByNick(result.Nick) != null);
        HubUser? user = result.Hub?.FindUserByNick(result.Nick);
        if (result.Hub != null && user != null)
        {
            // The packet came straight from the other client, so its sender address is the address of that user.
            result.Hub.SetUserAddress(user, sender);
        }
        this.Route(result);
    }

    /// <summary>
    /// Method that reads an ADC URES packet. The CID tells which hub and user sent it.
    /// </summary>
    private void HandleAdcPacket(Byte[] data, IPAddress sender)
    {
        String text = Encoding.UTF8.GetString(data).TrimEnd('\n');
        AdcCommand? command = AdcCommand.Parse(text);
        if (command == null)
        {
            return;
        }
        foreach (IHub hub in this._hubs.GetHubs())
        {
            if (!hub.IsAdc)
            {
                continue;
            }
            HubUser? user = hub.FindUserByCid(command.Cid);
            if (user == null)
            {
                continue;
            }
            hub.SetUserAddress(user, sender);
            SearchResult result = AdcHub.ParseResult(command, user);
            result.Hub = hub;
            this.Route(result);
            return;
        }
    }

    /// <summary>
    /// Method that raises ResultReceived for each active search the result belongs to.
    /// ADC results carry the token, NMDC results are matched by TTH or by the search terms.
    /// </summary>
    private void Route(SearchResult result)
    {
        List<SearchQuery> targets;
        lock (this._activeSearches)
        {
            targets = this._activeSearches
                .Where(query => BelongsTo(query, result))
                .ToList();
        }
        foreach (SearchQuery query in targets)
        {
            this.ResultReceived?.Invoke(this, new SearchResultEventArgs(query, result));
        }
    }

    /// <summary>
    /// Method that checks whether a result belongs to a search.
    /// </summary>
    private static bool BelongsTo(SearchQuery query, SearchResult result)
    {
        if (result.Token.Length > 0)
        {
            return result.Token == query.Token;
        }
        if (query.Tth != null)
        {
            return result.Tth == query.Tth;
        }
        String lowerPath = result.Path.ToLowerInvariant();
        return query.Terms.All(term => lowerPath.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Event raised for each result of an active search.
    /// </summary>
    public event EventHandler<SearchResultEventArgs>? ResultReceived;

    /// <summary>
    /// Highest value of the setting SearchResultsForActiveUsers.
    /// </summary>
    public const Int32 MaxResultsForActiveUsers = 50;

    /// <summary>
    /// Highest value of the setting SearchResultsForPassiveUsers. These results go through the hub, so a higher number adds load on
    /// the hub.
    /// </summary>
    public const Int32 MaxResultsForPassiveUsers = 20;

    private readonly HubManager _hubs;
    private readonly ShareManager _share;
    private readonly Listener _listener;
    private readonly Func<AppSettings> _settings;
    private readonly List<SearchQuery> _activeSearches = [];
}
