using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs.Adc;
using DcAvalonia.Core.Hubs.Nmdc;
using DcAvalonia.Core.Search;

namespace DcAvalonia.Core.Hubs;

/// <summary>
/// Class that keeps the open hubs and forwards their search and connection events to the managers.
/// </summary>
public sealed class HubManager
{
    /// <summary>
    /// Constructor that stores the client data hubs report.
    /// </summary>
    public HubManager(IClientContext client)
    {
        this._client = client;
    }

    /// <summary>
    /// Method that opens a hub and starts connecting. An address that is already open returns the open hub.
    /// </summary>
    public IHub Open(HubConnectOptions options)
    {
        HubAddress? address = HubAddress.Parse(options.Address);
        if (address == null)
        {
            throw new ArgumentException($"Invalid hub address: {options.Address}");
        }
        String normalized = address.ToString();
        IHub hub;
        lock (this._hubs)
        {
            IHub? existing = this._hubs.FirstOrDefault(open => String.Equals(open.Address, normalized, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                return existing;
            }
            hub = address.IsAdc ? new AdcHub(options, address, this._client) : new NmdcHub(options, address, this._client);
            this._hubs.Add(hub);
        }
        hub.SearchRequested += this.OnSearchRequested;
        hub.SearchResultReceived += this.OnSearchResultReceived;
        hub.PartialResultReceived += this.OnPartialResultReceived;
        hub.PeerConnectionRequested += this.OnPeerConnectionRequested;
        hub.StateChanged += this.OnHubStateChanged;
        AppLog.Info($"Opening hub {normalized}");
        this.HubOpened?.Invoke(this, hub);
        _ = hub.ConnectAsync();
        return hub;
    }

    /// <summary>
    /// Method that disconnects a hub and removes it.
    /// </summary>
    public async Task CloseAsync(IHub hub)
    {
        lock (this._hubs)
        {
            bool removed = this._hubs.Remove(hub);
            if (!removed)
            {
                return;
            }
        }
        hub.SearchRequested -= this.OnSearchRequested;
        hub.SearchResultReceived -= this.OnSearchResultReceived;
        hub.PartialResultReceived -= this.OnPartialResultReceived;
        hub.PeerConnectionRequested -= this.OnPeerConnectionRequested;
        hub.StateChanged -= this.OnHubStateChanged;
        await hub.DisconnectAsync().ConfigureAwait(false);
        this.HubClosed?.Invoke(this, hub);
        await this.SendIdentityToAllAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Method that disconnects all hubs.
    /// </summary>
    public async Task CloseAllAsync()
    {
        IReadOnlyList<IHub> hubs = this.GetHubs();
        foreach (IHub hub in hubs)
        {
            await this.CloseAsync(hub).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that returns a snapshot of the open hubs.
    /// </summary>
    public IReadOnlyList<IHub> GetHubs()
    {
        lock (this._hubs)
        {
            return [.. this._hubs];
        }
    }

    /// <summary>
    /// Method that adds a network that works like a hub for the transfer code but is not a hub connection, such as the DHT.
    /// It is not in the hub list, but FindHub finds it, searches go to it, and its search results and connection requests are passed on.
    /// </summary>
    public void RegisterNetwork(IHub network)
    {
        lock (this._hubs)
        {
            this._networks.Add(network);
        }
        network.SearchResultReceived += this.OnSearchResultReceived;
        network.PartialResultReceived += this.OnPartialResultReceived;
        network.PeerConnectionRequested += this.OnPeerConnectionRequested;
    }

    /// <summary>
    /// Method that returns the open hubs and the registered networks.
    /// </summary>
    public IReadOnlyList<IHub> GetHubsAndNetworks()
    {
        lock (this._hubs)
        {
            return [.. this._hubs, .. this._networks];
        }
    }

    /// <summary>
    /// Method that finds an open hub or a registered network by address.
    /// </summary>
    public IHub? FindHub(String address)
    {
        lock (this._hubs)
        {
            IHub? network = this._networks.FirstOrDefault(candidate => String.Equals(candidate.Address, address, StringComparison.OrdinalIgnoreCase));
            if (network != null)
            {
                return network;
            }
        }
        HubAddress? parsed = HubAddress.Parse(address);
        String normalized = parsed?.ToString() ?? address;
        lock (this._hubs)
        {
            return this._hubs.FirstOrDefault(hub => String.Equals(hub.Address, normalized, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Method that counts connected hubs by the rights of the local user, for the H: tag and the HN/HR/HO fields.
    /// </summary>
    public (Int32 Normal, Int32 Registered, Int32 Operator) GetHubCounts()
    {
        Int32 normal = 0;
        Int32 registered = 0;
        Int32 operatorCount = 0;
        foreach (IHub hub in this.GetHubs())
        {
            if (hub.State != HubState.Connected)
            {
                continue;
            }
            if (hub.IsOperator)
            {
                operatorCount++;
                continue;
            }
            if (hub.IsRegistered)
            {
                registered++;
                continue;
            }
            normal++;
        }

        // The hub being joined counts as a normal hub until the login finishes.
        return (Math.Max(1, normal), registered, operatorCount);
    }

    /// <summary>
    /// Method that sends the identity to every connected hub, after the share or the settings changed.
    /// </summary>
    public async Task SendIdentityToAllAsync()
    {
        foreach (IHub hub in this.GetHubs())
        {
            if (hub.State != HubState.Connected)
            {
                continue;
            }
            await hub.SendIdentityAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that sends a search to every connected hub.
    /// </summary>
    public async Task SearchAllAsync(SearchQuery query)
    {
        foreach (IHub hub in this.GetHubsAndNetworks())
        {
            await hub.SendSearchAsync(query).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that forwards a search from a hub.
    /// </summary>
    private void OnSearchRequested(Object? sender, IncomingSearch search)
    {
        this.SearchRequested?.Invoke(this, search);
    }

    /// <summary>
    /// Method that forwards a search result from a hub.
    /// </summary>
    private void OnSearchResultReceived(Object? sender, SearchResult result)
    {
        this.SearchResultReceived?.Invoke(this, result);
    }

    /// <summary>
    /// Method that forwards the blocks another user offers, from a hub.
    /// </summary>
    private void OnPartialResultReceived(Object? sender, PartialSearchResult result)
    {
        this.PartialResultReceived?.Invoke(this, result);
    }

    /// <summary>
    /// Method that forwards a peer connection request from a hub.
    /// </summary>
    private void OnPeerConnectionRequested(Object? sender, PeerConnectionRequest request)
    {
        this.PeerConnectionRequested?.Invoke(this, request);
    }

    /// <summary>
    /// Method that updates the hub counts on the other hubs when a login finishes.
    /// </summary>
    private void OnHubStateChanged(Object? sender, EventArgs args)
    {
        if (sender is not IHub hub || hub.State != HubState.Connected)
        {
            return;
        }
        _ = this.SendIdentityToAllAsync();
    }

    /// <summary>
    /// Event raised after a hub was opened.
    /// </summary>
    public event EventHandler<IHub>? HubOpened;

    /// <summary>
    /// Event raised after a hub was closed.
    /// </summary>
    public event EventHandler<IHub>? HubClosed;

    /// <summary>
    /// Event raised for searches from any hub.
    /// </summary>
    public event EventHandler<IncomingSearch>? SearchRequested;

    /// <summary>
    /// Event raised for search results that came through any hub.
    /// </summary>
    public event EventHandler<SearchResult>? SearchResultReceived;

    /// <summary>
    /// Event raised when another user tells through a hub which blocks of a file it has.
    /// </summary>
    public event EventHandler<PartialSearchResult>? PartialResultReceived;

    /// <summary>
    /// Event raised for peer connection requests from any hub.
    /// </summary>
    public event EventHandler<PeerConnectionRequest>? PeerConnectionRequested;

    private readonly IClientContext _client;
    private readonly List<IHub> _hubs = [];
    private readonly List<IHub> _networks = [];
}
