namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that holds the total download and upload speed of one second.
/// </summary>
public sealed class SpeedSample
{
    /// <summary>
    /// Local time of the sample.
    /// </summary>
    public required DateTime Time { get; init; }

    /// <summary>
    /// Total download speed in bytes per second.
    /// </summary>
    public required Double Download { get; init; }

    /// <summary>
    /// Total upload speed in bytes per second.
    /// </summary>
    public required Double Upload { get; init; }
}
