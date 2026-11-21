namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Enum that lists the kinds of entries the file list explorer gives their own icon and color.
/// </summary>
public enum FileCategory
{
    /// <summary>
    /// Folder.
    /// </summary>
    Folder,

    /// <summary>
    /// Video file.
    /// </summary>
    Video,

    /// <summary>
    /// Audio file.
    /// </summary>
    Audio,

    /// <summary>
    /// Image file.
    /// </summary>
    Image,

    /// <summary>
    /// Archive.
    /// </summary>
    Archive,

    /// <summary>
    /// Document.
    /// </summary>
    Document,

    /// <summary>
    /// Program or installer.
    /// </summary>
    Program,

    /// <summary>
    /// Any other file.
    /// </summary>
    File,
}
