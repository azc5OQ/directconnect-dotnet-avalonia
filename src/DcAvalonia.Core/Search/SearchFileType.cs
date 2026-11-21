namespace DcAvalonia.Core.Search;

/// <summary>
/// Enum that lists the file types a search can be limited to. The numbers match the NMDC data type field.
/// </summary>
public enum SearchFileType
{
    /// <summary>
    /// Any file or folder.
    /// </summary>
    Any = 1,

    /// <summary>
    /// Audio files.
    /// </summary>
    Audio = 2,

    /// <summary>
    /// Archives.
    /// </summary>
    Compressed = 3,

    /// <summary>
    /// Documents.
    /// </summary>
    Document = 4,

    /// <summary>
    /// Programs and installers.
    /// </summary>
    Executable = 5,

    /// <summary>
    /// Images.
    /// </summary>
    Picture = 6,

    /// <summary>
    /// Videos.
    /// </summary>
    Video = 7,

    /// <summary>
    /// Folders only.
    /// </summary>
    Directory = 8,

    /// <summary>
    /// Search by Tiger tree hash.
    /// </summary>
    Tth = 9,
}
