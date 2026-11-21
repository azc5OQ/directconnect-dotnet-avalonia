using System.Globalization;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Transfers;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows one upload request in the upload history.
/// </summary>
public sealed class UploadRecordRowViewModel
{
    /// <summary>
    /// Constructor that stores the history entry.
    /// </summary>
    public UploadRecordRowViewModel(UploadRecord record)
    {
        this.Record = record;
    }

    /// <summary>
    /// Method that formats a time as the time of day for today and with the date for older days.
    /// </summary>
    public static String FormatTime(DateTime time)
    {
        bool isToday = time.Date == DateTime.Today;
        return isToday ? time.ToString("HH:mm:ss", CultureInfo.InvariantCulture) : time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Method that formats a duration in seconds, minutes or hours.
    /// </summary>
    public static String FormatDuration(TimeSpan duration)
    {
        if (duration.TotalSeconds < 1)
        {
            return duration.TotalMilliseconds < 1 ? "under 1 ms" : $"{(Int32)duration.TotalMilliseconds} ms";
        }
        if (duration.TotalSeconds < 10)
        {
            return $"{duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s";
        }
        if (duration.TotalMinutes < 1)
        {
            return $"{(Int32)duration.TotalSeconds} s";
        }
        if (duration.TotalHours < 1)
        {
            return $"{(Int32)duration.TotalMinutes} min {duration.Seconds:00} s";
        }
        return $"{(Int32)duration.TotalHours} h {duration.Minutes:00} min";
    }

    /// <summary>
    /// The history entry.
    /// </summary>
    public UploadRecord Record { get; }

    /// <summary>
    /// Start time, used for sorting.
    /// </summary>
    public DateTime StartedAt => this.Record.StartedAt;

    /// <summary>
    /// Start time for display.
    /// </summary>
    public String TimeText => FormatTime(this.Record.StartedAt);

    /// <summary>
    /// Nick of the user.
    /// </summary>
    public String Nick => this.Record.Nick;

    /// <summary>
    /// Hub name.
    /// </summary>
    public String HubName => this.Record.HubName;

    /// <summary>
    /// IP address of the user.
    /// </summary>
    public String Ip => this.Record.Ip;

    /// <summary>
    /// Client the user announced.
    /// </summary>
    public String Client => this.Record.Client;

    /// <summary>
    /// File name, or "File list".
    /// </summary>
    public String FileName => this.Record.FileName;

    /// <summary>
    /// Local path of the file, shown as a tooltip.
    /// </summary>
    public String LocationText => this.Record.LocalPath.Length > 0 ? this.Record.LocalPath : this.Record.RequestedPath;

    /// <summary>
    /// Whether the entry points to a local file.
    /// </summary>
    public bool HasLocalPath => this.Record.LocalPath.Length > 0;

    /// <summary>
    /// Bytes sent, used for sorting.
    /// </summary>
    public Int64 BytesSent => this.Record.BytesSent;

    /// <summary>
    /// Bytes sent for display. A resumed upload names the offset it started at.
    /// </summary>
    public String SentText
    {
        get
        {
            bool refused = this.Record.BytesSent == 0 && this.Record.Result is UploadResult.NoFreeSlot or UploadResult.NotShared or UploadResult.Blocked or UploadResult.FileBlocked or UploadResult.NotAllowed;
            if (refused)
            {
                return String.Empty;
            }
            String sent = ByteSize.Format(this.Record.BytesSent);
            return this.Record.StartOffset > 0 ? $"{sent} (resumed at {ByteSize.Format(this.Record.StartOffset)})" : sent;
        }
    }

    /// <summary>
    /// Average speed, used for sorting.
    /// </summary>
    public Double AverageSpeed => this.Record.AverageSpeed;

    /// <summary>
    /// Average speed for display. Uploads that finish within a few milliseconds, as on the same computer, show no speed.
    /// </summary>
    public String SpeedText => this.Record.HasMeasurableSpeed ? ByteSize.FormatSpeed(this.Record.AverageSpeed) : String.Empty;

    /// <summary>
    /// Time the upload took, for display.
    /// </summary>
    public String DurationText => this.Record.BytesSent > 0 ? FormatDuration(this.Record.Duration) : String.Empty;

    /// <summary>
    /// How the request ended, for display.
    /// </summary>
    public String ResultText => this.Record.Result switch
    {
        UploadResult.Completed => "Completed",
        UploadResult.Interrupted => "Interrupted",
        UploadResult.NoFreeSlot => "No free slot",
        UploadResult.Blocked => "Blocked user",
        UploadResult.FileBlocked => "Blocked file",
        UploadResult.NotAllowed => "Not allowed",
        _ => "Not shared",
    };

    /// <summary>
    /// Whether the upload completed.
    /// </summary>
    public bool IsSuccess => this.Record.Result == UploadResult.Completed;

    /// <summary>
    /// Whether the upload was interrupted or refused for lack of slots.
    /// </summary>
    public bool IsWarning => this.Record.Result is UploadResult.Interrupted or UploadResult.NoFreeSlot;

    /// <summary>
    /// Whether the request named a file that is not shared, or was refused or stopped by a block or the allowed list.
    /// </summary>
    public bool IsError => this.Record.Result is UploadResult.NotShared or UploadResult.Blocked or UploadResult.FileBlocked or UploadResult.NotAllowed;
}
