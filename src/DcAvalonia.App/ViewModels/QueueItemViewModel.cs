using DcAvalonia.Core.Common;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows one download queue item with its progress.
/// </summary>
public sealed class QueueItemViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that stores the queue item.
    /// </summary>
    public QueueItemViewModel(QueueItem item)
    {
        this.Item = item;
    }

    /// <summary>
    /// Method that raises property changes for the values that change during a download.
    /// </summary>
    public void Refresh()
    {
        this.OnPropertyChanged(nameof(this.Progress));
        this.OnPropertyChanged(nameof(this.ProgressText));
        this.OnPropertyChanged(nameof(this.StatusText));
        this.OnPropertyChanged(nameof(this.SourcesText));
    }

    /// <summary>
    /// The queue item.
    /// </summary>
    public QueueItem Item { get; }

    /// <summary>
    /// File name.
    /// </summary>
    public String FileName => this.Item.FileName;

    /// <summary>
    /// Size in bytes, used for sorting.
    /// </summary>
    public Int64 Size => this.Item.Size;

    /// <summary>
    /// Size for display.
    /// </summary>
    public String SizeText => this.Item.IsFileList ? String.Empty : ByteSize.Format(this.Item.Size);

    /// <summary>
    /// Progress from 0 to 100.
    /// </summary>
    public Double Progress => this.Item.Size <= 0 ? 0 : Math.Min(100, this.Item.Downloaded * 100.0 / this.Item.Size);

    /// <summary>
    /// Progress for display.
    /// </summary>
    public String ProgressText => this.Item.IsFileList ? String.Empty : $"{this.Progress:0.0} %";

    /// <summary>
    /// State and error text.
    /// </summary>
    public String StatusText
    {
        get
        {
            String state = this.Item.Status switch
            {
                QueueItemStatus.Waiting => "Waiting",
                QueueItemStatus.Running => "Downloading",
                QueueItemStatus.Verifying => "Checking TTH",
                QueueItemStatus.Completed => "Done",
                QueueItemStatus.Failed => "Failed",
                QueueItemStatus.Paused => "Paused",
                _ => this.Item.Status.ToString(),
            };
            if (this.Item.ErrorMessage.Length > 0)
            {
                return $"{state}: {this.Item.ErrorMessage}";
            }
            if (this.Item.Status != QueueItemStatus.Waiting)
            {
                return state;
            }

            // A waiting item shows what happened at the last attempt to reach one of its sources.
            String reason = this.Item.Sources.Select(source => source.LastResult).FirstOrDefault(text => text.Length > 0) ?? String.Empty;
            return reason.Length > 0 ? $"{state}: {reason}" : state;
        }
    }

    /// <summary>
    /// Users who have the file.
    /// </summary>
    public String SourcesText => String.Join(", ", this.Item.Sources.Select(source => source.Nick));

    /// <summary>
    /// Local path of the finished file.
    /// </summary>
    public String TargetPath => this.Item.TargetPath;
}
