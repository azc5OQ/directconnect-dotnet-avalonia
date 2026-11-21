namespace DcAvalonia.Core.Common;

/// <summary>
/// Enum that lists the log levels from the most detailed to the most severe.
/// </summary>
public enum LogLevel
{
    /// <summary>
    /// Details for troubleshooting, such as every protocol line.
    /// </summary>
    Debug,

    /// <summary>
    /// Normal events, such as a hub login or a finished download.
    /// </summary>
    Info,

    /// <summary>
    /// Problems the client recovers from.
    /// </summary>
    Warning,

    /// <summary>
    /// Failures.
    /// </summary>
    Error,
}

/// <summary>
/// Enum that lists the parts of the client a log line comes from. Each category can be turned off in the settings.
/// </summary>
public enum LogCategory
{
    /// <summary>
    /// Startup, settings and other general events.
    /// </summary>
    General,

    /// <summary>
    /// Hub connections and hub status messages.
    /// </summary>
    Hub,

    /// <summary>
    /// Main chat and private messages.
    /// </summary>
    Chat,

    /// <summary>
    /// Every protocol line sent to and received from hubs.
    /// </summary>
    Protocol,

    /// <summary>
    /// Connections to other clients.
    /// </summary>
    Peer,

    /// <summary>
    /// Searches and search results.
    /// </summary>
    Search,

    /// <summary>
    /// Share scanning and hashing.
    /// </summary>
    Share,

    /// <summary>
    /// Downloads and uploads.
    /// </summary>
    Transfer,
}

/// <summary>
/// Class that holds one log line.
/// </summary>
public class LogEntry
{
    /// <summary>
    /// Local time of the line.
    /// </summary>
    public required DateTime Time { get; init; }

    /// <summary>
    /// Level of the line.
    /// </summary>
    public required LogLevel Level { get; init; }

    /// <summary>
    /// Category of the line.
    /// </summary>
    public required LogCategory Category { get; init; }

    /// <summary>
    /// Class and method that wrote the line.
    /// </summary>
    public required String Source { get; init; }

    /// <summary>
    /// Text of the line.
    /// </summary>
    public required String Message { get; init; }
}
