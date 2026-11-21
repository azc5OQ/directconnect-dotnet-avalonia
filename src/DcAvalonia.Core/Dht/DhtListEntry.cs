namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that holds one entry of a DHT node list: a node, or a source of a file with its size and whether it has only part of the file.
/// </summary>
public sealed class DhtListEntry
{
    /// <summary>
    /// Client ID in base32.
    /// </summary>
    public required String Cid { get; init; }

    /// <summary>
    /// IPv4 address.
    /// </summary>
    public required String Ip { get; init; }

    /// <summary>
    /// UDP port of the DHT.
    /// </summary>
    public required Int32 UdpPort { get; init; }

    /// <summary>
    /// Size of the file, for a source.
    /// </summary>
    public Int64 Size { get; init; }

    /// <summary>
    /// Whether a source has only part of the file because it is still downloading it.
    /// </summary>
    public bool IsPartial { get; init; }
}
