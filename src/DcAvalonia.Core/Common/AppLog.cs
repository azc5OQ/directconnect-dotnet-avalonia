using System.Runtime.CompilerServices;

namespace DcAvalonia.Core.Common;

/// <summary>
/// Class that writes log lines to a file, keeps the newest lines in memory for the log window and raises an event per line.
/// The settings choose the minimum level, the categories and whether the file is written. Errors are always logged.
/// </summary>
public static class AppLog
{
    private const Int32 MemoryCapacity = 3000;

    /// <summary>
    /// Method that sets the directory for the log file and starts a new log file.
    /// </summary>
    public static void Initialize(String directory)
    {
        Directory.CreateDirectory(directory);
        lock (_sync)
        {
            _filePath = Path.Combine(directory, "dcavalonia.log");
            File.WriteAllText(_filePath, String.Empty);
        }
    }

    /// <summary>
    /// Method that applies the log settings.
    /// </summary>
    public static void Configure(LogLevel minimumLevel, bool writeFile, IReadOnlySet<LogCategory> enabledCategories)
    {
        lock (_sync)
        {
            _minimumLevel = minimumLevel;
            _writeFile = writeFile;
            _enabledCategories = new HashSet<LogCategory>(enabledCategories);
        }
    }

    /// <summary>
    /// Method that checks whether a line with this level and category would be logged.
    /// Callers use it to skip building expensive messages, such as protocol traffic.
    /// </summary>
    public static bool IsEnabled(LogLevel level, LogCategory category)
    {
        if (level == LogLevel.Error)
        {
            return true;
        }
        if (level < _minimumLevel)
        {
            return false;
        }
        return _enabledCategories.Contains(category);
    }

    /// <summary>
    /// Method that writes a debug line.
    /// </summary>
    public static void Debug(String message, LogCategory? category = null, [CallerFilePath] String file = "", [CallerMemberName] String member = "")
    {
        Write(LogLevel.Debug, category ?? InferCategory(file), message, file, member);
    }

    /// <summary>
    /// Method that writes an information line.
    /// </summary>
    public static void Info(String message, LogCategory? category = null, [CallerFilePath] String file = "", [CallerMemberName] String member = "")
    {
        Write(LogLevel.Info, category ?? InferCategory(file), message, file, member);
    }

    /// <summary>
    /// Method that writes a warning line.
    /// </summary>
    public static void Warn(String message, LogCategory? category = null, [CallerFilePath] String file = "", [CallerMemberName] String member = "")
    {
        Write(LogLevel.Warning, category ?? InferCategory(file), message, file, member);
    }

    /// <summary>
    /// Method that writes an error line with the exception message and stack trace.
    /// </summary>
    public static void Error(String message, Exception exception, LogCategory? category = null, [CallerFilePath] String file = "", [CallerMemberName] String member = "")
    {
        Write(LogLevel.Error, category ?? InferCategory(file), $"{message}: {exception}", file, member);
    }

    /// <summary>
    /// Method that returns the newest lines kept in memory.
    /// </summary>
    public static IReadOnlyList<LogEntry> GetRecent()
    {
        lock (_sync)
        {
            return [.. _recent];
        }
    }

    /// <summary>
    /// Method that formats one log line, keeps it in memory, appends it to the file and raises EntryWritten.
    /// </summary>
    private static void Write(LogLevel level, LogCategory category, String message, String file, String member)
    {
        bool enabled = IsEnabled(level, category);
        if (!enabled)
        {
            return;
        }
        LogEntry entry = new()
        {
            Time = DateTime.Now,
            Level = level,
            Category = category,
            Source = $"{Path.GetFileNameWithoutExtension(file)}.{member}",
            Message = message,
        };
        String line = $"{entry.Time:yyyy-MM-dd HH:mm:ss.fff} {level.ToString().ToUpperInvariant()} {category} {entry.Source}: {message}";
        System.Diagnostics.Debug.WriteLine(line);
        lock (_sync)
        {
            _recent.Enqueue(entry);
            while (_recent.Count > MemoryCapacity)
            {
                _recent.Dequeue();
            }
            AppendToFile(line);
        }
        EntryWritten?.Invoke(null, entry);
    }

    /// <summary>
    /// Method that appends a line to the log file when the file is turned on. The caller holds the lock.
    /// </summary>
    private static void AppendToFile(String line)
    {
        if (_filePath == null || !_writeFile)
        {
            return;
        }
        try
        {
            File.AppendAllText(_filePath, $"{line}{Environment.NewLine}");
        }
        catch (IOException exception)
        {
            // The log must never stop the application, so a failed write only goes to the debug output.
            System.Diagnostics.Debug.WriteLine($"Log write failed: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that picks the category from the folder of the source file that wrote the line.
    /// </summary>
    private static LogCategory InferCategory(String file)
    {
        String normalized = file.Replace('\\', '/');
        bool status = normalized.Contains("/Transfers/", StringComparison.Ordinal);
        if (status)
        {
            return LogCategory.Transfer;
        }
        status = normalized.Contains("/Hubs/", StringComparison.Ordinal) || normalized.Contains("/HubList/", StringComparison.Ordinal);
        if (status)
        {
            return LogCategory.Hub;
        }
        status = normalized.Contains("/Search/", StringComparison.Ordinal);
        if (status)
        {
            return LogCategory.Search;
        }
        status = normalized.Contains("/Share/", StringComparison.Ordinal) || normalized.Contains("/Hashing/", StringComparison.Ordinal);
        if (status)
        {
            return LogCategory.Share;
        }
        status = normalized.Contains("/Net/", StringComparison.Ordinal);
        return status ? LogCategory.Peer : LogCategory.General;
    }

    /// <summary>
    /// Event raised for each logged line, on the thread that wrote it.
    /// </summary>
    public static event EventHandler<LogEntry>? EntryWritten;

    /// <summary>
    /// Full path of the log file, or null before Initialize.
    /// </summary>
    public static String? FilePath => _filePath;

    private static readonly Lock _sync = new();
    private static readonly Queue<LogEntry> _recent = new();
    private static String? _filePath;
    private static LogLevel _minimumLevel = LogLevel.Info;
    private static bool _writeFile = true;
    private static HashSet<LogCategory> _enabledCategories =
    [
        LogCategory.General,
        LogCategory.Hub,
        LogCategory.Peer,
        LogCategory.Search,
        LogCategory.Share,
        LogCategory.Transfer,
    ];
}
