using DcAvalonia.Core.Common;
using DcAvalonia.Core.Share;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows one folder of a file list in the folder tree.
/// </summary>
public sealed class FileListNodeViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that creates the node and its subfolder nodes.
    /// </summary>
    public FileListNodeViewModel(FileListDirectory directory)
    {
        this.Directory = directory;
    }

    /// <summary>
    /// Method that returns the folder name, which screen readers announce for the tree item.
    /// </summary>
    public override String ToString()
    {
        return this.Name;
    }

    /// <summary>
    /// The folder.
    /// </summary>
    public FileListDirectory Directory { get; }

    /// <summary>
    /// Folder name.
    /// </summary>
    public String Name => this.Directory.Name;

    /// <summary>
    /// Total size of the folder for display.
    /// </summary>
    public String SizeText => ByteSize.Format(this.Directory.TotalSize);

    /// <summary>
    /// Subfolder nodes.
    /// </summary>
    public List<FileListNodeViewModel> Children
    {
        get
        {
            // The nodes of the subfolders are created when the tree first asks for them. A list with many thousand folders
            // would otherwise create all nodes at once when the list opens.
            this._children ??= this.Directory.Directories
                .OrderBy(child => child.Name, StringComparer.OrdinalIgnoreCase)
                .Select(child => new FileListNodeViewModel(child))
                .ToList();
            return this._children;
        }
    }

    /// <summary>
    /// Whether the node is expanded in the tree.
    /// </summary>
    public bool IsExpanded
    {
        get => this._isExpanded;
        set => this.SetProperty(ref this._isExpanded, value);
    }

    private bool _isExpanded;
    private List<FileListNodeViewModel>? _children;
}
