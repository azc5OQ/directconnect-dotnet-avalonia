namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Enum that lists the ways the file list explorer can show the content of a folder.
/// </summary>
public enum FileViewMode
{
    /// <summary>
    /// Table with name, type, size and TTH columns.
    /// </summary>
    Details,

    /// <summary>
    /// Small icons in columns that flow from top to bottom.
    /// </summary>
    List,

    /// <summary>
    /// Small icons in rows that flow from left to right.
    /// </summary>
    SmallIcons,

    /// <summary>
    /// Large icons with the name below.
    /// </summary>
    LargeIcons,

    /// <summary>
    /// Medium icons with name, type and size beside them.
    /// </summary>
    Tiles,
}
