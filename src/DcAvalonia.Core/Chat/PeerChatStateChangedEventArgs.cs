namespace DcAvalonia.Core.Chat;

/// <summary>
/// Class that tells which private chat changed the way its messages go, and why.
/// </summary>
public sealed class PeerChatStateChangedEventArgs : EventArgs
{
    /// <summary>
    /// Constructor that stores the chat, the new state and the reason.
    /// </summary>
    public PeerChatStateChangedEventArgs(String key, PeerChatState state, String reason)
    {
        this.Key = key;
        this.State = state;
        this.Reason = reason;
    }

    /// <summary>
    /// Key of the chat, made by PeerChatManager.MakeKey from the hub address and the user.
    /// </summary>
    public String Key { get; }

    /// <summary>
    /// The new state.
    /// </summary>
    public PeerChatState State { get; }

    /// <summary>
    /// Why messages go through the hub, as a sentence. Empty for the other states.
    /// </summary>
    public String Reason { get; }
}
