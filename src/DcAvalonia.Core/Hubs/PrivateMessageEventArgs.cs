namespace DcAvalonia.Core.Hubs;

/// <summary>
/// Class that carries a private message and the user on the other side of the conversation.
/// </summary>
public class PrivateMessageEventArgs : EventArgs
{
    /// <summary>
    /// Constructor that stores the other user and the message.
    /// </summary>
    public PrivateMessageEventArgs(HubUser otherUser, ChatMessage message, bool isDirect = false)
    {
        this.OtherUser = otherUser;
        this.Message = message;
        this.IsDirect = isDirect;
    }

    /// <summary>
    /// User on the other side of the conversation.
    /// </summary>
    public HubUser OtherUser { get; }

    /// <summary>
    /// The message.
    /// </summary>
    public ChatMessage Message { get; }

    /// <summary>
    /// Whether the message came over a direct encrypted connection with the other client instead of through the hub.
    /// </summary>
    public bool IsDirect { get; }
}
