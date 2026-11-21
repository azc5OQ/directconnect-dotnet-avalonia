namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that describes one file refused to one user until the app closes.
/// </summary>
public sealed class BlockedFile
{
    /// <summary>
    /// Nick of the user.
    /// </summary>
    public required String Nick { get; init; }

    /// <summary>
    /// Name of the hub.
    /// </summary>
    public required String HubName { get; init; }

    /// <summary>
    /// Address of the hub, which together with the nick recognises an NMDC user.
    /// </summary>
    public required String HubAddress { get; init; }

    /// <summary>
    /// Client ID of an ADC user.
    /// </summary>
    public required String Cid { get; init; }

    /// <summary>
    /// File as the other client requests it, for example "TTH/..." or "files.xml.bz2".
    /// </summary>
    public required String Identifier { get; init; }

    /// <summary>
    /// File name for display.
    /// </summary>
    public required String FileName { get; init; }

    /// <summary>
    /// Time of blocking.
    /// </summary>
    public DateTime BlockedAt { get; } = DateTime.Now;
}
