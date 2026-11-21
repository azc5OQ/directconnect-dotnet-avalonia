namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that names a file this client publishes in the DHT: a shared file, or a file that is still downloading and whose
/// downloaded blocks are offered (partial file sharing).
/// </summary>
public sealed class DhtPublishedFile
{
    /// <summary>
    /// TTH of the file in base32.
    /// </summary>
    public required String Tth { get; init; }

    /// <summary>
    /// Size of the file in bytes.
    /// </summary>
    public required Int64 Size { get; init; }

    /// <summary>
    /// Whether the file is still downloading.
    /// </summary>
    public bool IsPartial { get; init; }
}
