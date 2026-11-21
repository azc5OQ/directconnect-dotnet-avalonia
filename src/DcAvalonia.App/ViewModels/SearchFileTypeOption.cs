using DcAvalonia.Core.Search;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that pairs a search file type with its display name for the type selector.
/// </summary>
public class SearchFileTypeOption
{
    /// <summary>
    /// Constructor that stores the type and the name.
    /// </summary>
    public SearchFileTypeOption(SearchFileType type, String name)
    {
        this.Type = type;
        this.Name = name;
    }

    /// <summary>
    /// File type.
    /// </summary>
    public SearchFileType Type { get; }

    /// <summary>
    /// Display name.
    /// </summary>
    public String Name { get; }
}
