namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that describes one download a peer connection performs: what to request and where to write it.
/// </summary>
public class DownloadRequest
{
    /// <summary>
    /// Queue item being downloaded.
    /// </summary>
    public required QueueItem Item { get; init; }

    /// <summary>
    /// Source the request goes to.
    /// </summary>
    public required QueueSource Source { get; init; }

    /// <summary>
    /// What the request asks for: a file list, the leaf hashes of a file or a run of blocks of a file.
    /// </summary>
    public required DownloadRequestKind Kind { get; init; }

    /// <summary>
    /// Identifier sent in GET: "files.xml.bz2" or "TTH/root".
    /// </summary>
    public required String Identifier { get; init; }

    /// <summary>
    /// Offset of the first requested byte.
    /// </summary>
    public required Int64 StartOffset { get; init; }

    /// <summary>
    /// Number of requested bytes, or -1 for the whole resource.
    /// </summary>
    public required Int64 Length { get; init; }

    /// <summary>
    /// Number of the first requested block of the file. Only used for runs of blocks.
    /// </summary>
    public Int32 FirstBlock { get; init; }

    /// <summary>
    /// Number of requested blocks. Only used for runs of blocks.
    /// </summary>
    public Int32 BlockCount { get; init; }

    /// <summary>
    /// Whether the other client is asked to compress the data with zlib (the ZL1 flag).
    /// </summary>
    public bool Compress { get; init; }

    /// <summary>
    /// Type word sent in GET: "tthl" for leaf hashes, "file" for everything else.
    /// </summary>
    public String Type => this.Kind == DownloadRequestKind.TreeLeaves ? "tthl" : "file";

    /// <summary>
    /// Whether the download manager has the result of this request. A second result for the same request is ignored.
    /// </summary>
    internal bool IsCompleted { get; set; }

    /// <summary>
    /// Whether a received block did not match its leaf hash.
    /// </summary>
    internal bool HasFailedBlock { get; set; }

    /// <summary>
    /// Received leaf hashes of a TreeLeaves request.
    /// </summary>
    internal MemoryStream? LeafData { get; set; }
}
