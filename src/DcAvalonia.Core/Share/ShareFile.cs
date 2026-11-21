namespace DcAvalonia.Core.Share;

/// <summary>
/// Class that holds one local file in the share.
/// </summary>
public class ShareFile
{
    /// <summary>
    /// File name.
    /// </summary>
    public required String Name { get; init; }

    /// <summary>
    /// Full local path.
    /// </summary>
    public required String FullPath { get; init; }

    /// <summary>
    /// Virtual path with '/' separators, starting with the virtual folder name.
    /// </summary>
    public required String VirtualPath { get; init; }

    /// <summary>
    /// Lower case virtual path, kept for fast name searches.
    /// </summary>
    public required String LowerVirtualPath { get; init; }

    /// <summary>
    /// Size in bytes.
    /// </summary>
    public required Int64 Size { get; init; }

    /// <summary>
    /// Last write time in UTC ticks.
    /// </summary>
    public required Int64 ModifiedTicks { get; init; }

    /// <summary>
    /// TTH in base32, or null until the file is hashed.
    /// </summary>
    public String? Tth { get; set; }
}
