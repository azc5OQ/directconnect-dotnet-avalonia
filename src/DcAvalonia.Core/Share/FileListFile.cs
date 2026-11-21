namespace DcAvalonia.Core.Share;

/// <summary>
/// Class that holds one file from a downloaded file list.
/// </summary>
public class FileListFile
{
    /// <summary>
    /// File name.
    /// </summary>
    public required String Name { get; init; }

    /// <summary>
    /// Size in bytes.
    /// </summary>
    public required Int64 Size { get; init; }

    /// <summary>
    /// TTH in base32.
    /// </summary>
    public required String Tth { get; init; }

    /// <summary>
    /// Folder that holds the file.
    /// </summary>
    public required FileListDirectory Directory { get; init; }

    /// <summary>
    /// Virtual path with '/' separators.
    /// </summary>
    public String VirtualPath => this.Directory.VirtualPath.Length == 0 ? this.Name : $"{this.Directory.VirtualPath}/{this.Name}";
}
