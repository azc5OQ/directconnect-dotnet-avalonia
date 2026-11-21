using DcAvalonia.Core.Hubs;

namespace DcAvalonia.Core.Search;

/// <summary>
/// Class that holds a search another user sent, with the data needed to answer it.
/// </summary>
public class IncomingSearch
{
    /// <summary>
    /// Hub the search came through.
    /// </summary>
    public required IHub Hub { get; init; }

    /// <summary>
    /// The parsed query.
    /// </summary>
    public required SearchQuery Query { get; init; }

    /// <summary>
    /// Whether results go back through the hub. False means UDP to ReplyHost and ReplyPort.
    /// </summary>
    public bool IsPassive { get; init; }

    /// <summary>
    /// Host for UDP results.
    /// </summary>
    public String ReplyHost { get; init; } = String.Empty;

    /// <summary>
    /// Port for UDP results.
    /// </summary>
    public Int32 ReplyPort { get; init; }

    /// <summary>
    /// Nick of the user who searched, used for passive NMDC results.
    /// </summary>
    public String RequesterNick { get; init; } = String.Empty;

    /// <summary>
    /// SID of the user who searched, used for ADC results.
    /// </summary>
    public String RequesterSid { get; init; } = String.Empty;
}
