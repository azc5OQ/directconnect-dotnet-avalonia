namespace DcAvalonia.Core.Hubs;

/// <summary>
/// Class that describes a request from a hub to open a TCP connection to another client.
/// </summary>
public class PeerConnectionRequest
{
    /// <summary>
    /// Hub the request came from.
    /// </summary>
    public required IHub Hub { get; init; }

    /// <summary>
    /// Host to connect to.
    /// </summary>
    public required String Host { get; init; }

    /// <summary>
    /// Port to connect to.
    /// </summary>
    public required Int32 Port { get; init; }

    /// <summary>
    /// ADC token that identifies the connection. Empty on NMDC.
    /// </summary>
    public String Token { get; init; } = String.Empty;

    /// <summary>
    /// The remote user when the hub knows it, which is always the case on ADC.
    /// </summary>
    public HubUser? User { get; init; }

    /// <summary>
    /// Whether the remote side asked for TLS.
    /// </summary>
    public bool UseTls { get; init; }

    /// <summary>
    /// Local port the connection is opened from, or 0 for any port. NAT traversal uses the local port of the hub connection,
    /// because the router of this side already lets answers to that port in.
    /// </summary>
    public Int32 LocalPort { get; init; }

    /// <summary>
    /// Whether this side waits for the other side to start the handshake, as the side that accepted a connection does.
    /// With NAT traversal both sides open the connection, so the two roles are assigned by the messages that arranged it.
    /// </summary>
    public bool AcceptsHandshake { get; init; }
}
