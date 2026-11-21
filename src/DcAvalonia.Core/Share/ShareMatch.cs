namespace DcAvalonia.Core.Share;

/// <summary>
/// Class that holds one shared file or folder that matched an incoming search.
/// </summary>
public class ShareMatch
{
    /// <summary>
    /// Virtual path with '/' separators and no leading separator.
    /// </summary>
    public String VirtualPath { get; init; } = String.Empty;

    /// <summary>
    /// Size in bytes. For folders it is the total of the folder.
    /// </summary>
    public Int64 Size { get; init; }

    /// <summary>
    /// TTH in base32. Empty for folders.
    /// </summary>
    public String Tth { get; init; } = String.Empty;

    /// <summary>
    /// Whether the match is a folder.
    /// </summary>
    public bool IsDirectory { get; init; }
}
