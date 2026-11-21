using System.Globalization;
using DcAvalonia.Core.Common;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows one file in the download folder on the Downloaded files tab of the queue page.
/// </summary>
public sealed class DownloadedFileViewModel
{
    /// <summary>
    /// Constructor that reads the name, size and time of the file and its folder below the download folder.
    /// </summary>
    public DownloadedFileViewModel(String fullPath, String downloadFolder)
    {
        FileInfo info = new(fullPath);
        this.FullPath = fullPath;
        this.IsPartial = fullPath.EndsWith(".dctmp", StringComparison.OrdinalIgnoreCase);
        this.Name = this.IsPartial ? Path.GetFileNameWithoutExtension(fullPath) : info.Name;
        String folder = Path.GetRelativePath(downloadFolder, info.DirectoryName ?? downloadFolder);
        this.Folder = folder == "." ? String.Empty : folder;
        this.Size = info.Exists ? info.Length : 0;
        this.Modified = info.Exists ? info.LastWriteTime : DateTime.MinValue;
    }

    /// <summary>
    /// Method that returns the name, which screen readers announce for the row.
    /// </summary>
    public override String ToString()
    {
        return this.Name;
    }

    /// <summary>
    /// Full path of the file.
    /// </summary>
    public String FullPath { get; }

    /// <summary>
    /// File name, without the extension of partial downloads.
    /// </summary>
    public String Name { get; }

    /// <summary>
    /// Folder below the download folder, empty for files directly in it.
    /// </summary>
    public String Folder { get; }

    /// <summary>
    /// Whether the file is an unfinished download.
    /// </summary>
    public bool IsPartial { get; }

    /// <summary>
    /// State of the file for display.
    /// </summary>
    public String StateText => this.IsPartial ? "Partial download" : "Finished";

    /// <summary>
    /// Size in bytes, used for sorting.
    /// </summary>
    public Int64 Size { get; }

    /// <summary>
    /// Size for display.
    /// </summary>
    public String SizeText => ByteSize.Format(this.Size);

    /// <summary>
    /// Time of the last write, used for sorting.
    /// </summary>
    public DateTime Modified { get; }

    /// <summary>
    /// Time of the last write for display.
    /// </summary>
    public String ModifiedText => this.Modified.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
