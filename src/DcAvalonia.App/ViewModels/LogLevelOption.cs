using DcAvalonia.Core.Common;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that pairs a log level with its display name for level selectors.
/// </summary>
public class LogLevelOption
{
    /// <summary>
    /// Constructor that stores the level and the display name.
    /// </summary>
    public LogLevelOption(LogLevel level, String displayName)
    {
        this.Level = level;
        this.DisplayName = displayName;
    }

    /// <summary>
    /// Log level.
    /// </summary>
    public LogLevel Level { get; }

    /// <summary>
    /// Name shown in the selector.
    /// </summary>
    public String DisplayName { get; }
}
