namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that holds one entry of the upload history: who asked for which shared file and how the upload ended.
/// </summary>
public sealed class UploadRecord
{
    /// <summary>
    /// Row number in the history file, set when the entry is stored. Newer entries have higher numbers.
    /// </summary>
    public Int64 Id { get; set; }

    /// <summary>
    /// Local time the request arrived or the upload started.
    /// </summary>
    public required DateTime StartedAt { get; init; }

    /// <summary>
    /// Local time the upload ended. Equal to StartedAt for refused requests.
    /// </summary>
    public required DateTime FinishedAt { get; init; }

    /// <summary>
    /// Nick of the user who asked.
    /// </summary>
    public required String Nick { get; init; }

    /// <summary>
    /// Name of the hub the user is on.
    /// </summary>
    public String HubName { get; init; } = String.Empty;

    /// <summary>
    /// Address of the hub the user is on.
    /// </summary>
    public String HubAddress { get; init; } = String.Empty;

    /// <summary>
    /// CID of the user on ADC hubs.
    /// </summary>
    public String Cid { get; init; } = String.Empty;

    /// <summary>
    /// IP address the peer connection came from.
    /// </summary>
    public String Ip { get; init; } = String.Empty;

    /// <summary>
    /// Client name and version the user announced on the hub.
    /// </summary>
    public String Client { get; init; } = String.Empty;

    /// <summary>
    /// What was requested.
    /// </summary>
    public required UploadKind Kind { get; init; }

    /// <summary>
    /// File name, or "File list".
    /// </summary>
    public required String FileName { get; init; }

    /// <summary>
    /// Full local path of a shared file. Empty for the file list and for files that are not shared.
    /// </summary>
    public String LocalPath { get; init; } = String.Empty;

    /// <summary>
    /// Path or TTH the user asked for.
    /// </summary>
    public String RequestedPath { get; init; } = String.Empty;

    /// <summary>
    /// Full size of the file.
    /// </summary>
    public Int64 FileSize { get; init; }

    /// <summary>
    /// Offset the upload started at. A value above zero means the user resumed an earlier download.
    /// </summary>
    public Int64 StartOffset { get; init; }

    /// <summary>
    /// Bytes sent.
    /// </summary>
    public Int64 BytesSent { get; init; }

    /// <summary>
    /// How the request ended.
    /// </summary>
    public required UploadResult Result { get; init; }

    /// <summary>
    /// Time the upload took.
    /// </summary>
    public TimeSpan Duration => this.FinishedAt - this.StartedAt;

    /// <summary>
    /// Whether the upload took long enough for the clock to measure a speed.
    /// </summary>
    public bool HasMeasurableSpeed => this.BytesSent > 0 && this.Duration.TotalMilliseconds >= 20;

    /// <summary>
    /// Average speed in bytes per second, or zero when the upload was too short to measure.
    /// </summary>
    public Double AverageSpeed => this.HasMeasurableSpeed ? this.BytesSent / this.Duration.TotalSeconds : 0;
}
