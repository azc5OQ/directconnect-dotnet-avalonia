namespace DcAvalonia.Core.Dht;

/// <summary>
/// Enum that lists the kinds of DHT searches, with the numbers of the field TY of the command SCH.
/// </summary>
public enum DhtSearchType
{
    /// <summary>
    /// Search for the users who have a file.
    /// </summary>
    File = 1,

    /// <summary>
    /// Search for the nodes closest to an ID, used to fill the node table.
    /// </summary>
    Node = 3,

    /// <summary>
    /// Search for the nodes a file is published to.
    /// </summary>
    Store = 4,
}
