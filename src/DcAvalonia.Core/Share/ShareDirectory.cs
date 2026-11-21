namespace DcAvalonia.Core.Share;

/// <summary>
/// Class that holds one folder in the share with its subfolders and files.
/// </summary>
public class ShareDirectory
{
    /// <summary>
    /// Method that sums the sizes of hashed files in this folder and all subfolders.
    /// </summary>
    public Int64 GetHashedSize()
    {
        Int64 total = this.Files
            .Where(file => file.Tth != null)
            .Sum(file => file.Size);
        foreach (ShareDirectory child in this.Directories)
        {
            total += child.GetHashedSize();
        }
        return total;
    }

    /// <summary>
    /// Folder name as other users see it.
    /// </summary>
    public required String Name { get; init; }

    /// <summary>
    /// Virtual path with '/' separators.
    /// </summary>
    public required String VirtualPath { get; init; }

    /// <summary>
    /// Lower case virtual path, kept for fast name searches.
    /// </summary>
    public required String LowerVirtualPath { get; init; }

    /// <summary>
    /// Subfolders.
    /// </summary>
    public List<ShareDirectory> Directories { get; } = [];

    /// <summary>
    /// Files in this folder.
    /// </summary>
    public List<ShareFile> Files { get; } = [];
}
