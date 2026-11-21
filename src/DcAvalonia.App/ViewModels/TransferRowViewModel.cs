using DcAvalonia.Core.Common;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows one running transfer in the transfers panel.
/// </summary>
public sealed class TransferRowViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that stores the transfer.
    /// </summary>
    public TransferRowViewModel(Transfer transfer)
    {
        this.Transfer = transfer;
    }

    /// <summary>
    /// Method that raises property changes for progress, speed and time left.
    /// </summary>
    public void Refresh()
    {
        this.OnPropertyChanged(nameof(this.Progress));
        this.OnPropertyChanged(nameof(this.ProgressText));
        this.OnPropertyChanged(nameof(this.SpeedText));
        this.OnPropertyChanged(nameof(this.TimeLeftText));
    }

    /// <summary>
    /// The transfer.
    /// </summary>
    public Transfer Transfer { get; }

    /// <summary>
    /// Whether the transfer is a download.
    /// </summary>
    public bool IsDownload => this.Transfer.Direction == TransferDirection.Download;

    /// <summary>
    /// Icon resource key for the direction.
    /// </summary>
    public String DirectionIconKey => this.IsDownload ? "IconDownload" : "IconUpload";

    /// <summary>
    /// Nick of the other user.
    /// </summary>
    public String Nick => this.Transfer.Nick;

    /// <summary>
    /// File name.
    /// </summary>
    public String FileName => this.Transfer.FileName;

    /// <summary>
    /// Hub name.
    /// </summary>
    public String HubName => this.Transfer.HubName;

    /// <summary>
    /// Progress of the whole file from 0 to 100.
    /// </summary>
    public Double Progress
    {
        get
        {
            Int64 fileSize = this.Transfer.FileSize > 0 ? this.Transfer.FileSize : this.Transfer.Size;
            if (fileSize <= 0)
            {
                return 0;
            }
            Int64 done = this.Transfer.StartOffset + this.Transfer.Transferred;
            return Math.Min(100, done * 100.0 / fileSize);
        }
    }

    /// <summary>
    /// Bytes done and total for display.
    /// </summary>
    public String ProgressText
    {
        get
        {
            Int64 fileSize = this.Transfer.FileSize > 0 ? this.Transfer.FileSize : this.Transfer.Size;
            Int64 done = this.Transfer.StartOffset + this.Transfer.Transferred;
            return $"{ByteSize.Format(done)} of {ByteSize.Format(fileSize)}";
        }
    }

    /// <summary>
    /// Speed for display.
    /// </summary>
    public String SpeedText => ByteSize.FormatSpeed(this.Transfer.Speed);

    /// <summary>
    /// Estimated time left for display.
    /// </summary>
    public String TimeLeftText
    {
        get
        {
            Double speed = this.Transfer.Speed;
            Int64 left = this.Transfer.Size - this.Transfer.Transferred;
            if (speed < 1 || left <= 0)
            {
                return String.Empty;
            }
            TimeSpan time = TimeSpan.FromSeconds(left / speed);
            return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");
        }
    }
}
