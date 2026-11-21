namespace DcAvalonia.Core.Hubs;

/// <summary>
/// Enum that lists the kinds of chat lines.
/// </summary>
public enum ChatMessageKind
{
    /// <summary>
    /// Normal chat line from a user.
    /// </summary>
    Chat,

    /// <summary>
    /// Third person line, written with /me.
    /// </summary>
    Action,

    /// <summary>
    /// Message from the hub or from the client itself, such as connection status.
    /// </summary>
    Status,
}

/// <summary>
/// Enum that sorts status lines, so the settings can choose which of them appear in hub chat.
/// </summary>
public enum ChatStatusKind
{
    /// <summary>
    /// The line is a user message.
    /// </summary>
    None,

    /// <summary>
    /// Connecting, logging in, disconnecting and reconnecting.
    /// </summary>
    Connection,

    /// <summary>
    /// Messages the hub itself sends, including login errors.
    /// </summary>
    HubMessage,

    /// <summary>
    /// Notices about the detected or selected text encoding.
    /// </summary>
    Encoding,

    /// <summary>
    /// Users joining and leaving.
    /// </summary>
    JoinPart,
}

/// <summary>
/// Class that holds one chat line in a hub or a private conversation.
/// </summary>
public class ChatMessage
{
    /// <summary>
    /// Local time the line arrived.
    /// </summary>
    public DateTime Timestamp { get; init; } = DateTime.Now;

    /// <summary>
    /// Nick of the sender. Empty for status lines.
    /// </summary>
    public String Nick { get; init; } = String.Empty;

    /// <summary>
    /// Text of the line.
    /// </summary>
    public String Text { get; init; } = String.Empty;

    /// <summary>
    /// Kind of the line.
    /// </summary>
    public ChatMessageKind Kind { get; init; } = ChatMessageKind.Chat;

    /// <summary>
    /// Kind of status line. None for user messages.
    /// </summary>
    public ChatStatusKind StatusKind { get; init; } = ChatStatusKind.None;

    /// <summary>
    /// Whether the local user wrote the line.
    /// </summary>
    public bool IsSelf { get; init; }

    /// <summary>
    /// Whether the sender is an operator.
    /// </summary>
    public bool IsFromOperator { get; init; }
}
