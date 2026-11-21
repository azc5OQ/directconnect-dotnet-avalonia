namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows a folder waiting for confirmation before it is shared, with a warning when the folder looks private.
/// </summary>
public class PendingShareFolder
{
    /// <summary>
    /// Constructor that stores the path and the warning.
    /// </summary>
    public PendingShareFolder(String path, String warning)
    {
        this.Path = path;
        this.Warning = warning;
    }

    /// <summary>
    /// Full local path.
    /// </summary>
    public String Path { get; }

    /// <summary>
    /// Warning text, or empty when the folder looks safe to share.
    /// </summary>
    public String Warning { get; }

    /// <summary>
    /// Whether the folder has a warning.
    /// </summary>
    public bool HasWarning => this.Warning.Length > 0;
}
