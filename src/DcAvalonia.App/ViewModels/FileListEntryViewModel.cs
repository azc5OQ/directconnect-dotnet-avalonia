using System.Globalization;
using Avalonia.Media;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Share;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows one subfolder or file in the content area of a file list explorer.
/// </summary>
public sealed class FileListEntryViewModel
{
    /// <summary>
    /// Constructor that creates a folder entry.
    /// </summary>
    public FileListEntryViewModel(FileListDirectory directory)
    {
        this.Directory = directory;
        this.Name = directory.Name;
        this.Size = directory.TotalSize;
        this.Tth = String.Empty;
        this.Category = FileCategory.Folder;
        this.TypeText = "Folder";
        this.VirtualPath = directory.VirtualPath;
        this.ContentsText = $"{directory.TotalFiles} files, {directory.Directories.Count} subfolders";
    }

    /// <summary>
    /// Constructor that creates a file entry.
    /// </summary>
    public FileListEntryViewModel(FileListFile file)
    {
        this.File = file;
        this.Name = file.Name;
        this.Size = file.Size;
        this.Tth = file.Tth;
        this.Category = FileTypeCatalog.GetCategory(file.Name);
        String extension = Path.GetExtension(file.Name).TrimStart('.').ToUpperInvariant();
        this.TypeText = extension.Length == 0 ? "File" : $"{extension} file";
        this.VirtualPath = file.VirtualPath;
        this.ContentsText = String.Empty;
    }

    /// <summary>
    /// Method that returns the name, which screen readers announce for the list item.
    /// </summary>
    public override String ToString()
    {
        return this.Name;
    }

    /// <summary>
    /// Folder of a folder entry, or null.
    /// </summary>
    public FileListDirectory? Directory { get; }

    /// <summary>
    /// File of a file entry, or null.
    /// </summary>
    public FileListFile? File { get; }

    /// <summary>
    /// Whether the entry is a folder.
    /// </summary>
    public bool IsFolder => this.Directory != null;

    /// <summary>
    /// Name.
    /// </summary>
    public String Name { get; }

    /// <summary>
    /// Size in bytes, used for sorting.
    /// </summary>
    public Int64 Size { get; }

    /// <summary>
    /// Size for display.
    /// </summary>
    public String SizeText => ByteSize.Format(this.Size);

    /// <summary>
    /// Size with the exact number of bytes.
    /// </summary>
    public String ExactSizeText => $"{ByteSize.Format(this.Size)} ({this.Size.ToString("N0", CultureInfo.InvariantCulture)} bytes)";

    /// <summary>
    /// TTH of a file entry.
    /// </summary>
    public String Tth { get; }

    /// <summary>
    /// Whether the entry has a TTH, which folders do not.
    /// </summary>
    public bool HasTth => this.Tth.Length > 0;

    /// <summary>
    /// Kind of entry that picks the icon and its color.
    /// </summary>
    public FileCategory Category { get; }

    /// <summary>
    /// Kind of entry for display, for example "MKV file".
    /// </summary>
    public String TypeText { get; }

    /// <summary>
    /// Category name for display, for example "Video".
    /// </summary>
    public String CategoryText => FileTypeCatalog.GetTypeName(this.Category);

    /// <summary>
    /// Second line of a tile: the type and the size.
    /// </summary>
    public String TileDetailText => this.IsFolder ? $"Folder · {this.SizeText}" : $"{this.TypeText} · {this.SizeText}";

    /// <summary>
    /// Path inside the file list with '/' separators.
    /// </summary>
    public String VirtualPath { get; }

    /// <summary>
    /// Number of files and subfolders of a folder entry.
    /// </summary>
    public String ContentsText { get; }

    /// <summary>
    /// Icon resource key.
    /// </summary>
    public String IconKey => FileTypeCatalog.GetIconKey(this.Category);

    /// <summary>
    /// Icon color.
    /// </summary>
    public IBrush IconBrush => FileTypeCatalog.GetBrush(this.Category);

    /// <summary>
    /// Faint icon color behind large icons.
    /// </summary>
    public IBrush IconBackground => FileTypeCatalog.GetBackground(this.Category);

    /// <summary>
    /// Key that sorts folders before files and then by name.
    /// </summary>
    public String SortKey => $"{(this.IsFolder ? "0" : "1")}{this.Name.ToLowerInvariant()}";
}
