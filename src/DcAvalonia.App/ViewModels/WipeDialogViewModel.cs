using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using DcAvalonia.Core.Common;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that asks how many times files are overwritten with random data, then wipes them and shows the progress.
/// Every delete of downloaded data in the client goes through it.
/// </summary>
public sealed class WipeDialogViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that stores the shell for settings, the client folders and notices.
    /// </summary>
    public WipeDialogViewModel(MainWindowViewModel shell)
    {
        this._shell = shell;
        this.OnConfirmCommand = new(this.OnConfirmAsync);
        this.OnCancelCommand = new(this.OnCancel);
    }

    /// <summary>
    /// Method that opens the dialog for a request, with the default number of passes selected.
    /// </summary>
    public void Open(WipeRequest request)
    {
        if (this._isRunning)
        {
            this._shell.ShowNotice("A wipe is still running.", true);
            return;
        }
        this._request = request;
        this.Title = request.Title;
        this.Description = request.Description;
        this.OffersFileLists = request.OffersFileLists;
        this.IncludeFileLists = request.OffersFileLists;
        this.Passes = Math.Clamp(this._shell.Client.Settings.WipePasses, SecureDelete.MinimumPasses, SecureDelete.MaximumPasses);
        this.ProgressValue = 0;
        this.ProgressText = String.Empty;
        this.IsOpen = true;
    }

    /// <summary>
    /// Method that wipes the files of the request with the chosen number of passes.
    /// Files go one after another on a background task, while the dialog shows the bytes written.
    /// </summary>
    private async Task OnConfirmAsync()
    {
        WipeRequest? request = this._request;
        if (request == null || this._isRunning)
        {
            return;
        }
        this.IsRunning = true;
        this._stopRequested = false;
        Int32 passes = this._passes;
        Int32 wiped = 0;
        Int32 failed = 0;
        Int64 written = 0;
        try
        {
            request.BeforeWipe?.Invoke();
            List<String> files = request.Files().ToList();
            bool withFileLists = this._offersFileLists && this._includeFileLists;
            if (withFileLists)
            {
                files.AddRange(SecureDelete.ListFiles(this._shell.Client.FileListDirectory));
            }
            Int64 total = Math.Max(1, files.Sum(GetLength) * passes);
            Task job = Task.Run(async () =>
            {
                foreach (String file in files)
                {
                    if (this._stopRequested)
                    {
                        break;
                    }
                    try
                    {
                        await SecureDelete.DeleteFileWithRetryAsync(file, passes, count => Interlocked.Add(ref written, count), CancellationToken.None).ConfigureAwait(false);
                        wiped++;
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        failed++;
                        AppLog.Warn($"Wiping {file} failed: {exception.Message}");
                    }
                }
            });
            while (!job.IsCompleted)
            {
                this.UpdateProgress(Interlocked.Read(ref written), total, wiped, files.Count);
                await Task.Delay(150);
            }
            await job;
            this.UpdateProgress(total, total, wiped, files.Count);
            if (request.TidyFolder != null)
            {
                SecureDelete.RemoveEmptyFolders(request.TidyFolder);
            }
            request.AfterWipe?.Invoke();
            this.ShowResult(wiped, failed, passes, files.Count);
        }
        catch (Exception exception)
        {
            AppLog.Error("Wiping files failed", exception);
            this._shell.ShowNotice($"Wiping failed: {exception.Message}", true);
        }
        finally
        {
            this.IsRunning = false;
            this.IsOpen = false;
            this._request = null;
        }
    }

    /// <summary>
    /// Method that closes the dialog, or asks a running wipe to stop after the current file.
    /// </summary>
    private void OnCancel()
    {
        if (this._isRunning)
        {
            this._stopRequested = true;
            this.ProgressText = "Stopping after the current file";
            return;
        }
        this.IsOpen = false;
        this._request = null;
    }

    /// <summary>
    /// Method that shows the progress of the running wipe.
    /// </summary>
    private void UpdateProgress(Int64 written, Int64 total, Int32 wiped, Int32 count)
    {
        this.ProgressValue = Math.Min(100, written * 100.0 / total);
        String percent = this.ProgressValue.ToString("0", CultureInfo.InvariantCulture);
        this.ProgressText = $"{wiped} of {count} files deleted, {percent} %";
    }

    /// <summary>
    /// Method that tells the user how the wipe ended.
    /// </summary>
    private void ShowResult(Int32 wiped, Int32 failed, Int32 passes, Int32 count)
    {
        String passText = passes == 1 ? "1 random overwrite" : $"{passes} random overwrites";
        String fileText = wiped == 1 ? "1 file" : $"{wiped} files";
        if (failed > 0)
        {
            this._shell.ShowNotice($"Deleted {fileText} after {passText}. {failed} could not be deleted because they are in use or protected. The log names them.", true);
            return;
        }
        if (wiped < count)
        {
            this._shell.ShowNotice($"Stopped. Deleted {fileText} after {passText}, {count - wiped} were left.", false);
            return;
        }
        this._shell.ShowNotice($"Deleted {fileText} after {passText}.", false);
    }

    /// <summary>
    /// Method that sets the number of passes when one of the three choices is checked.
    /// </summary>
    private void SelectPasses(bool isChecked, Int32 passes)
    {
        if (!isChecked)
        {
            return;
        }
        this.Passes = passes;
    }

    /// <summary>
    /// Method that returns the length of a file, or zero when it is gone.
    /// </summary>
    private static Int64 GetLength(String path)
    {
        FileInfo info = new(path);
        return info.Exists ? info.Length : 0;
    }

    /// <summary>
    /// Command to start the wipe.
    /// </summary>
    public AsyncRelayCommand OnConfirmCommand { get; }

    /// <summary>
    /// Command to close the dialog or stop a running wipe.
    /// </summary>
    public RelayCommand OnCancelCommand { get; }

    /// <summary>
    /// Whether the dialog is shown.
    /// </summary>
    public bool IsOpen
    {
        get => this._isOpen;
        private set => this.SetProperty(ref this._isOpen, value);
    }

    /// <summary>
    /// Whether files are being wiped.
    /// </summary>
    public bool IsRunning
    {
        get => this._isRunning;
        private set
        {
            bool changed = this.SetProperty(ref this._isRunning, value);
            if (changed)
            {
                this.OnPropertyChanged(nameof(this.CancelText));
            }
        }
    }

    /// <summary>
    /// Text of the cancel button: Cancel before the wipe, Stop during it.
    /// </summary>
    public String CancelText => this._isRunning ? "Stop" : "Cancel";

    /// <summary>
    /// Dialog title.
    /// </summary>
    public String Title
    {
        get => this._title;
        private set => this.SetProperty(ref this._title, value);
    }

    /// <summary>
    /// Sentence that says what will be deleted.
    /// </summary>
    public String Description
    {
        get => this._description;
        private set => this.SetProperty(ref this._description, value);
    }

    /// <summary>
    /// Number of random overwrites before each file is deleted, from 1 to 3.
    /// </summary>
    public Int32 Passes
    {
        get => this._passes;
        set
        {
            bool changed = this.SetProperty(ref this._passes, Math.Clamp(value, SecureDelete.MinimumPasses, SecureDelete.MaximumPasses));
            if (!changed)
            {
                return;
            }
            this.OnPropertyChanged(nameof(this.IsOnePass));
            this.OnPropertyChanged(nameof(this.IsTwoPasses));
            this.OnPropertyChanged(nameof(this.IsThreePasses));
        }
    }

    /// <summary>
    /// Whether one overwrite is chosen.
    /// </summary>
    public bool IsOnePass
    {
        get => this._passes == 1;
        set => this.SelectPasses(value, 1);
    }

    /// <summary>
    /// Whether two overwrites are chosen.
    /// </summary>
    public bool IsTwoPasses
    {
        get => this._passes == 2;
        set => this.SelectPasses(value, 2);
    }

    /// <summary>
    /// Whether three overwrites are chosen.
    /// </summary>
    public bool IsThreePasses
    {
        get => this._passes == 3;
        set => this.SelectPasses(value, 3);
    }

    /// <summary>
    /// Whether the dialog offers to wipe the file lists of browsed users too.
    /// </summary>
    public bool OffersFileLists
    {
        get => this._offersFileLists;
        private set => this.SetProperty(ref this._offersFileLists, value);
    }

    /// <summary>
    /// Whether the file lists of browsed users are wiped too.
    /// </summary>
    public bool IncludeFileLists
    {
        get => this._includeFileLists;
        set => this.SetProperty(ref this._includeFileLists, value);
    }

    /// <summary>
    /// Progress of the running wipe from 0 to 100.
    /// </summary>
    public Double ProgressValue
    {
        get => this._progressValue;
        private set => this.SetProperty(ref this._progressValue, value);
    }

    /// <summary>
    /// Files done and percentage of the running wipe.
    /// </summary>
    public String ProgressText
    {
        get => this._progressText;
        private set => this.SetProperty(ref this._progressText, value);
    }

    private readonly MainWindowViewModel _shell;
    private WipeRequest? _request;
    private bool _isOpen;
    private bool _isRunning;
    private volatile bool _stopRequested;
    private String _title = String.Empty;
    private String _description = String.Empty;
    private Int32 _passes = SecureDelete.DefaultPasses;
    private bool _offersFileLists;
    private bool _includeFileLists;
    private Double _progressValue;
    private String _progressText = String.Empty;
}
