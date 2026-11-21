using DcAvalonia.Core.Share;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that holds one folder in the clickable path above the content of a file list explorer tab.
/// </summary>
public sealed class BreadcrumbItem
{
    /// <summary>
    /// Constructor that stores the folder and its title.
    /// </summary>
    public BreadcrumbItem(FileListDirectory directory, String title, bool isFirst)
    {
        this.Directory = directory;
        this.Title = title;
        this.IsFirst = isFirst;
    }

    /// <summary>
    /// Method that returns the title, which screen readers announce for the path item.
    /// </summary>
    public override String ToString()
    {
        return this.Title;
    }

    /// <summary>
    /// The folder.
    /// </summary>
    public FileListDirectory Directory { get; }

    /// <summary>
    /// Folder name, or the user's nick for the root.
    /// </summary>
    public String Title { get; }

    /// <summary>
    /// Whether this is the first item, which has no separator before it.
    /// </summary>
    public bool IsFirst { get; }

    /// <summary>
    /// Whether a separator is drawn before the item.
    /// </summary>
    public bool HasSeparator => !this.IsFirst;
}
