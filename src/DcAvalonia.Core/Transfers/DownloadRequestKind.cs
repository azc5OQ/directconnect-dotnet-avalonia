namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Enum that lists what a download request asks another client for.
/// </summary>
public enum DownloadRequestKind
{
    /// <summary>
    /// The file list of the user.
    /// </summary>
    FileList,

    /// <summary>
    /// The Tiger tree leaves of a file: one hash per block, used to check each block when it arrives.
    /// </summary>
    TreeLeaves,

    /// <summary>
    /// A run of blocks of a file.
    /// </summary>
    FileBlocks,
}
