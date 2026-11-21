using System.Collections.ObjectModel;
using System.Text;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;
using DcAvalonia.Core.Common;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that feeds the log window: it collects log lines from all threads, applies the level and text filter and keeps the newest lines.
/// </summary>
public sealed class LogWindowViewModel : ViewModelBase
{
    private const Int32 MaxLines = 3000;

    /// <summary>
    /// Constructor that loads the lines already in memory and subscribes to new ones.
    /// </summary>
    public LogWindowViewModel(MainWindowViewModel shell)
    {
        this._shell = shell;
        this._backgroundOpacity = shell.Client.Settings.LogWindowOpacity;
        this._isTopmost = shell.Client.Settings.LogWindowTopmost;
        this._selectedLevel = this.LevelOptions[0];
        this.OnClearCommand = new(this.OnClear);
        this.OnCopyAllCommand = new(this.OnCopyAllAsync);
        this.OnOpenFolderCommand = new(this.OnOpenFolder);
        this.OnCloseCommand = new(this.OnClose);
        foreach (LogEntry entry in AppLog.GetRecent())
        {
            this._all.Add(new LogEntryViewModel(entry));
        }
        this.RebuildVisible();
        AppLog.EntryWritten += this.OnEntryWritten;
        this._flushTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, this.OnFlushTimer);
        this._flushTimer.Start();
    }

    /// <summary>
    /// Method that stores the window options in the settings.
    /// </summary>
    public void SaveOptions()
    {
        this._shell.Client.Settings.LogWindowOpacity = this._backgroundOpacity;
        this._shell.Client.Settings.LogWindowTopmost = this._isTopmost;
        this._shell.Client.SaveSettings();
    }

    /// <summary>
    /// Method that collects a new line from any thread for the next flush.
    /// </summary>
    private void OnEntryWritten(Object? sender, LogEntry entry)
    {
        lock (this._pending)
        {
            this._pending.Add(entry);
        }
    }

    /// <summary>
    /// Method that adds the collected lines to the list on the UI thread.
    /// </summary>
    private void OnFlushTimer(Object? sender, EventArgs args)
    {
        List<LogEntry> batch;
        lock (this._pending)
        {
            if (this._pending.Count == 0)
            {
                return;
            }
            batch = [.. this._pending];
            this._pending.Clear();
        }
        bool hasError = batch.Any(entry => entry.Level == LogLevel.Error);
        if (hasError && !this._shell.IsLogOpen)
        {
            this._shell.HasUnseenErrors = true;
        }
        foreach (LogEntry entry in batch)
        {
            LogEntryViewModel line = new(entry);
            this._all.Add(line);
            bool visible = !this._isPaused && this.Matches(line);
            if (visible)
            {
                this.Entries.Add(line);
            }
        }
        this.TrimLists();
        this.CountText = $"{this.Entries.Count} lines";
    }

    /// <summary>
    /// Method that removes the oldest lines above the limit.
    /// </summary>
    private void TrimLists()
    {
        Int32 extra = this._all.Count - MaxLines;
        if (extra > 0)
        {
            this._all.RemoveRange(0, extra);
        }
        while (this.Entries.Count > MaxLines)
        {
            this.Entries.RemoveAt(0);
        }
    }

    /// <summary>
    /// Method that fills the visible list again after a filter change.
    /// </summary>
    private void RebuildVisible()
    {
        this.Entries.Clear();
        foreach (LogEntryViewModel line in this._all)
        {
            bool visible = this.Matches(line);
            if (visible)
            {
                this.Entries.Add(line);
            }
        }
        this.CountText = $"{this.Entries.Count} lines";
    }

    /// <summary>
    /// Method that checks a line against the level and text filter.
    /// </summary>
    private bool Matches(LogEntryViewModel line)
    {
        if (line.Entry.Level < this._selectedLevel.Level)
        {
            return false;
        }
        String filter = this._filterText.Trim().ToLowerInvariant();
        if (filter.Length == 0)
        {
            return true;
        }
        return line.SearchText.Contains(filter, StringComparison.Ordinal);
    }

    /// <summary>
    /// Method that empties the window. The log file keeps the lines.
    /// </summary>
    private void OnClear()
    {
        this._all.Clear();
        this.Entries.Clear();
        this.CountText = "0 lines";
    }

    /// <summary>
    /// Method that copies the visible lines to the clipboard.
    /// </summary>
    private async Task OnCopyAllAsync()
    {
        StringBuilder builder = new();
        foreach (LogEntryViewModel line in this.Entries)
        {
            builder.AppendLine($"{line.TimeText} {line.LevelText} {line.CategoryText} {line.Message}");
        }
        await StorageService.CopyTextAsync(builder.ToString());
    }

    /// <summary>
    /// Method that opens the folder with the log file.
    /// </summary>
    private void OnOpenFolder()
    {
        String? folder = Path.GetDirectoryName(AppLog.FilePath ?? String.Empty);
        bool status = String.IsNullOrEmpty(folder);
        if (status)
        {
            return;
        }
        StorageService.OpenFolder(folder!);
    }

    /// <summary>
    /// Method that closes the window.
    /// </summary>
    private void OnClose()
    {
        this._shell.IsLogOpen = false;
    }

    /// <summary>
    /// Command to empty the window.
    /// </summary>
    public RelayCommand OnClearCommand { get; }

    /// <summary>
    /// Command to copy the visible lines.
    /// </summary>
    public AsyncRelayCommand OnCopyAllCommand { get; }

    /// <summary>
    /// Command to open the log folder.
    /// </summary>
    public RelayCommand OnOpenFolderCommand { get; }

    /// <summary>
    /// Command to close the window.
    /// </summary>
    public RelayCommand OnCloseCommand { get; }

    /// <summary>
    /// Visible log lines.
    /// </summary>
    public ObservableCollection<LogEntryViewModel> Entries { get; } = [];

    /// <summary>
    /// Level filter options.
    /// </summary>
    public IReadOnlyList<LogLevelOption> LevelOptions { get; } =
    [
        new LogLevelOption(LogLevel.Debug, "All levels"),
        new LogLevelOption(LogLevel.Info, "Info and above"),
        new LogLevelOption(LogLevel.Warning, "Warnings and errors"),
        new LogLevelOption(LogLevel.Error, "Errors only"),
    ];

    /// <summary>
    /// Selected level filter.
    /// </summary>
    public LogLevelOption SelectedLevel
    {
        get => this._selectedLevel;
        set
        {
            bool changed = this.SetProperty(ref this._selectedLevel, value ?? this.LevelOptions[0]);
            if (changed)
            {
                this.RebuildVisible();
            }
        }
    }

    /// <summary>
    /// Text in the filter box.
    /// </summary>
    public String FilterText
    {
        get => this._filterText;
        set
        {
            bool changed = this.SetProperty(ref this._filterText, value ?? String.Empty);
            if (changed)
            {
                this.RebuildVisible();
            }
        }
    }

    /// <summary>
    /// Whether new lines are held back from the visible list.
    /// </summary>
    public bool IsPaused
    {
        get => this._isPaused;
        set
        {
            bool changed = this.SetProperty(ref this._isPaused, value);
            if (changed && !value)
            {
                this.RebuildVisible();
            }
        }
    }

    /// <summary>
    /// Opacity of the window background from 0.3 to 1. The text stays fully visible.
    /// </summary>
    public Double BackgroundOpacity
    {
        get => this._backgroundOpacity;
        set => this.SetProperty(ref this._backgroundOpacity, Math.Clamp(value, 0.3, 1));
    }

    /// <summary>
    /// Whether the window stays above other windows.
    /// </summary>
    public bool IsTopmost
    {
        get => this._isTopmost;
        set => this.SetProperty(ref this._isTopmost, value);
    }

    /// <summary>
    /// Number of visible lines.
    /// </summary>
    public String CountText
    {
        get => this._countText;
        set => this.SetProperty(ref this._countText, value);
    }

    private readonly MainWindowViewModel _shell;
    private readonly List<LogEntryViewModel> _all = [];
    private readonly List<LogEntry> _pending = [];
    private readonly DispatcherTimer _flushTimer;
    private LogLevelOption _selectedLevel;
    private String _filterText = String.Empty;
    private bool _isPaused;
    private Double _backgroundOpacity;
    private bool _isTopmost;
    private String _countText = String.Empty;
}
