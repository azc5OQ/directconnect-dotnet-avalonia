using DcAvalonia.Core.Common;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that sums up the upload history of one shared file: how often it was asked for, by how many users and how much was sent.
/// </summary>
public sealed class UploadFileStatViewModel
{
    /// <summary>
    /// Constructor that sums up the entries of one file.
    /// </summary>
    public UploadFileStatViewModel(IReadOnlyList<UploadRecord> records)
    {
        UploadRecord newest = records
            .OrderByDescending(record => record.StartedAt)
            .First();
        this.Name = newest.FileName;
        this.LocalPath = newest.LocalPath;
        String location = newest.LocalPath.Length > 0 ? newest.LocalPath : $"Not shared: {newest.RequestedPath}";
        if (newest.Kind == UploadKind.FileList)
        {
            location = "List of your shared files";
        }
        this.LocationText = location;
        this.Requests = records.Count;
        this.Completed = records.Count(record => record.Result == UploadResult.Completed);
        this.BytesSent = records.Sum(record => record.BytesSent);
        this.UserCount = records
            .Select(record => record.Nick)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        this.LastRequest = newest.StartedAt;
    }

    /// <summary>
    /// File name.
    /// </summary>
    public String Name { get; }

    /// <summary>
    /// Full local path, or empty for the file list and files that are not shared.
    /// </summary>
    public String LocalPath { get; }

    /// <summary>
    /// Whether the entry points to a local file.
    /// </summary>
    public bool HasLocalPath => this.LocalPath.Length > 0;

    /// <summary>
    /// Where the file is, for display.
    /// </summary>
    public String LocationText { get; }

    /// <summary>
    /// Number of requests.
    /// </summary>
    public Int32 Requests { get; }

    /// <summary>
    /// Number of completed uploads.
    /// </summary>
    public Int32 Completed { get; }

    /// <summary>
    /// Bytes sent in all uploads of the file.
    /// </summary>
    public Int64 BytesSent { get; }

    /// <summary>
    /// Bytes sent for display.
    /// </summary>
    public String BytesSentText => ByteSize.Format(this.BytesSent);

    /// <summary>
    /// Number of different users who asked for the file.
    /// </summary>
    public Int32 UserCount { get; }

    /// <summary>
    /// Time of the newest request, used for sorting.
    /// </summary>
    public DateTime LastRequest { get; }

    /// <summary>
    /// Time of the newest request for display.
    /// </summary>
    public String LastRequestText => UploadRecordRowViewModel.FormatTime(this.LastRequest);
}
