namespace DcAvalonia.Core.Settings;

/// <summary>
/// Enum that says whether other clients can open TCP connections to this client.
/// </summary>
public enum ConnectionMode
{
    /// <summary>
    /// The client accepts incoming TCP and UDP traffic on its ports.
    /// </summary>
    Active,

    /// <summary>
    /// The client is behind a firewall or NAT and only opens outgoing connections.
    /// </summary>
    Passive,

    /// <summary>
    /// The client asks the router to forward its ports (UPnP or NAT-PMP). When the router does and has a public address,
    /// the client works like in active mode, otherwise like in passive mode.
    /// </summary>
    Automatic,
}
