namespace DcAvalonia.Core.Share;

/// <summary>
/// Class that holds one folder from a downloaded file list.
/// </summary>
public class FileListDirectory
{
    /// <summary>
    /// Method that computes TotalSize and TotalFiles for this folder and all subfolders.
    /// </summary>
    public void ComputeTotals()
    {
        Int64 size = this.Files.Sum(file => file.Size);
        Int32 count = this.Files.Count;
        foreach (FileListDirectory child in this.Directories)
        {
            child.ComputeTotals();
            size += child.TotalSize;
            count += child.TotalFiles;
        }
        this.TotalSize = size;
        this.TotalFiles = count;
    }

    /// <summary>
    /// Method that returns all files in this folder and its subfolders.
    /// </summary>
    public IEnumerable<FileListFile> EnumerateAllFiles()
    {
        foreach (FileListFile file in this.Files)
        {
            yield return file;
        }
        foreach (FileListDirectory child in this.Directories)
        {
            foreach (FileListFile file in child.EnumerateAllFiles())
            {
                yield return file;
            }
        }
    }

    /// <summary>
    /// Folder name. Empty for the root.
    /// </summary>
    public required String Name { get; init; }

    /// <summary>
    /// Parent folder, or null for the root.
    /// </summary>
    public FileListDirectory? Parent { get; init; }

    /// <summary>
    /// Virtual path with '/' separators. Empty for the root.
    /// </summary>
    public String VirtualPath
    {
        get
        {
            if (this.Parent == null)
            {
                return String.Empty;
            }
            String parentPath = this.Parent.VirtualPath;
            return parentPath.Length == 0 ? this.Name : $"{parentPath}/{this.Name}";
        }
    }

    /// <summary>
    /// Subfolders.
    /// </summary>
    public List<FileListDirectory> Directories { get; } = [];

    /// <summary>
    /// Files in this folder.
    /// </summary>
    public List<FileListFile> Files { get; } = [];

    /// <summary>
    /// Total size of all files below this folder, valid after ComputeTotals.
    /// </summary>
    public Int64 TotalSize { get; private set; }

    /// <summary>
    /// Number of all files below this folder, valid after ComputeTotals.
    /// </summary>
    public Int32 TotalFiles { get; private set; }
}
