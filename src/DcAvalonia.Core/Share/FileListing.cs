namespace DcAvalonia.Core.Share;

/// <summary>
/// Class that holds a parsed file list of another user.
/// </summary>
public class FileListing
{
    /// <summary>
    /// CID of the user the list belongs to.
    /// </summary>
    public String Cid { get; set; } = String.Empty;

    /// <summary>
    /// Client that generated the list.
    /// </summary>
    public String Generator { get; set; } = String.Empty;

    /// <summary>
    /// Root folder. Its subfolders are the shared folders of the user.
    /// </summary>
    public required FileListDirectory Root { get; init; }

    /// <summary>
    /// Why the list could not be read to its end, for example invalid XML from the client that wrote it or a file that ends early.
    /// The folders and files before that point are in Root. Empty when the whole list was read.
    /// </summary>
    public String ReadError { get; set; } = String.Empty;
}
