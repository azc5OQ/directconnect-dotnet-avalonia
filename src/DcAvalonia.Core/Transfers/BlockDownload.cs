namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that holds the download state of one queued file while the client runs: the block map, the leaf hashes the blocks are checked against
/// and the requests that are open on peer connections. The download manager reads and changes it under its lock.
/// </summary>
internal sealed class BlockDownload
{
    /// <summary>
    /// Blocks of the file. Null until the block size is known, which needs the leaf hashes or the decision to download without them.
    /// </summary>
    public BlockMap? Map { get; set; }

    /// <summary>
    /// Hash of each block, received from another client and checked against the TTH of the file. Null when no leaves are available,
    /// in which case blocks are not checked one by one and only the finished file is checked.
    /// </summary>
    public Byte[][]? Leaves { get; set; }

    /// <summary>
    /// Whether a peer connection is fetching the leaf hashes now. Other connections get no request for this file until it is done.
    /// </summary>
    public bool LeavesRequested { get; set; }

    /// <summary>
    /// Whether a source answered that it has no leaf hashes, or sent hashes that do not match the TTH.
    /// </summary>
    public bool LeavesUnavailable { get; set; }

    /// <summary>
    /// Number of requests for this file that peer connections have not finished yet.
    /// </summary>
    public Int32 OpenRequests { get; set; }

    /// <summary>
    /// Whether the finished file is being checked and moved.
    /// </summary>
    public bool IsFinishing { get; set; }

    /// <summary>
    /// Time of the last request or result for this file. A running file without open requests goes back to waiting some seconds after it.
    /// </summary>
    public DateTime LastActivity { get; set; } = DateTime.Now;

    /// <summary>
    /// Streams that write blocks of this file now. Their unfinished blocks count towards the progress shown in the queue.
    /// </summary>
    public List<BlockWriteStream> Writers { get; } = [];
}
