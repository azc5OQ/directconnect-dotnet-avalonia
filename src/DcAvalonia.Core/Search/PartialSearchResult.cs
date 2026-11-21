using DcAvalonia.Core.Hubs;

namespace DcAvalonia.Core.Search;

/// <summary>
/// Class that holds one PSR command: another user tells which blocks of a file it is downloading it has (partial file sharing).
/// </summary>
public sealed class PartialSearchResult
{
    /// <summary>
    /// Hub the sender was found on.
    /// </summary>
    public required IHub Hub { get; init; }

    /// <summary>
    /// The sender.
    /// </summary>
    public required HubUser User { get; init; }

    /// <summary>
    /// TTH of the file in base32.
    /// </summary>
    public required String Tth { get; init; }

    /// <summary>
    /// Blocks the sender has, as ranges whose end is the first block after the range.
    /// </summary>
    public required List<(Int32 Start, Int32 End)> Blocks { get; init; }

    /// <summary>
    /// Address the command came from over UDP. Empty when it came through the hub.
    /// </summary>
    public String SenderHost { get; init; } = String.Empty;

    /// <summary>
    /// UDP port (the field U4) on which the sender wants the blocks of this client in return. 0 when it wants no answer.
    /// </summary>
    public Int32 ReplyPort { get; init; }
}
