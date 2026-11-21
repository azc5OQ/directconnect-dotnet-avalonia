namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that holds the content of dht.json: the time it was saved and the saved nodes.
/// </summary>
public sealed class DhtSavedState
{
    /// <summary>
    /// Time the file was saved, in UTC.
    /// </summary>
    public DateTime SavedAt { get; set; }

    /// <summary>
    /// Saved nodes.
    /// </summary>
    public List<DhtListEntry> Nodes { get; set; } = [];
}
