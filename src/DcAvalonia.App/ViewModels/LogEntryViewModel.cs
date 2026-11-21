using DcAvalonia.Core.Common;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows one log line in the log window.
/// </summary>
public sealed class LogEntryViewModel
{
    /// <summary>
    /// Constructor that stores the log line.
    /// </summary>
    public LogEntryViewModel(LogEntry entry)
    {
        this.Entry = entry;
        this.SearchText = $"{entry.Category} {entry.Source} {entry.Message}".ToLowerInvariant();
    }

    /// <summary>
    /// The log line.
    /// </summary>
    public LogEntry Entry { get; }

    /// <summary>
    /// Time as hours, minutes, seconds and milliseconds.
    /// </summary>
    public String TimeText => this.Entry.Time.ToString("HH:mm:ss.fff");

    /// <summary>
    /// Short level name.
    /// </summary>
    public String LevelText => this.Entry.Level switch
    {
        LogLevel.Debug => "DBG",
        LogLevel.Info => "INF",
        LogLevel.Warning => "WRN",
        _ => "ERR",
    };

    /// <summary>
    /// Category name.
    /// </summary>
    public String CategoryText => this.Entry.Category.ToString();

    /// <summary>
    /// Text of the line.
    /// </summary>
    public String Message => this.Entry.Message;

    /// <summary>
    /// Class and method that wrote the line, shown as a tooltip.
    /// </summary>
    public String Source => this.Entry.Source;

    /// <summary>
    /// Whether the line is an error.
    /// </summary>
    public bool IsError => this.Entry.Level == LogLevel.Error;

    /// <summary>
    /// Whether the line is a warning.
    /// </summary>
    public bool IsWarning => this.Entry.Level == LogLevel.Warning;

    /// <summary>
    /// Whether the line is a debug line.
    /// </summary>
    public bool IsDebug => this.Entry.Level == LogLevel.Debug;

    /// <summary>
    /// Lower case text used by the filter box.
    /// </summary>
    public String SearchText { get; }
}
