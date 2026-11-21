namespace DcAvalonia.Core.Hubs;

/// <summary>
/// Enum that lists the connection states of a hub.
/// </summary>
public enum HubState
{
    /// <summary>
    /// No connection is open.
    /// </summary>
    Disconnected,

    /// <summary>
    /// The TCP or TLS connection is being opened.
    /// </summary>
    Connecting,

    /// <summary>
    /// The connection is open and the login handshake runs.
    /// </summary>
    Handshake,

    /// <summary>
    /// The hub asked for a password and waits for it.
    /// </summary>
    WaitingForPassword,

    /// <summary>
    /// Login finished. Chat, search and user list work.
    /// </summary>
    Connected,
}
