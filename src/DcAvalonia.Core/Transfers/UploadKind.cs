namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Enum that says what an upload sends.
/// </summary>
public enum UploadKind
{
    /// <summary>
    /// A shared file.
    /// </summary>
    File,

    /// <summary>
    /// The list of shared files.
    /// </summary>
    FileList,

    /// <summary>
    /// The Tiger tree leaves of a shared file.
    /// </summary>
    TreeLeaves,
}
