namespace DcAvalonia.Core.Chat;

/// <summary>
/// Enum that tells which way private messages with a user go.
/// </summary>
public enum PeerChatState
{
    /// <summary>
    /// Messages go through the hub.
    /// </summary>
    Hub,

    /// <summary>
    /// A direct encrypted connection was asked for and is not open yet. Messages go through the hub until it is open.
    /// </summary>
    Connecting,

    /// <summary>
    /// Messages go directly to the other client over an encrypted connection (the ADC extension CCPM).
    /// </summary>
    Direct,
}
