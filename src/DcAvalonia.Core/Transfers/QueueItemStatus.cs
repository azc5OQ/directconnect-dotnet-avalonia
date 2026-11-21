namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Enum that lists the states of a download queue item.
/// </summary>
public enum QueueItemStatus
{
    /// <summary>
    /// The item waits for a source to come online and connect.
    /// </summary>
    Waiting,

    /// <summary>
    /// The item is downloading.
    /// </summary>
    Running,

    /// <summary>
    /// The TTH of the finished file is being checked.
    /// </summary>
    Verifying,

    /// <summary>
    /// The file is downloaded and checked.
    /// </summary>
    Completed,

    /// <summary>
    /// The download failed and is not retried.
    /// </summary>
    Failed,

    /// <summary>
    /// The user paused the item.
    /// </summary>
    Paused,
}
