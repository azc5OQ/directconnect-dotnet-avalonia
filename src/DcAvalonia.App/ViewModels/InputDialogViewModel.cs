using CommunityToolkit.Mvvm.Input;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that holds the dialog that asks for one line of text. Hub commands with a "line:question" placeholder open it.
/// </summary>
public sealed class InputDialogViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that creates the commands.
    /// </summary>
    public InputDialogViewModel()
    {
        this.OnAcceptCommand = new(this.OnAccept);
        this.OnCancelCommand = new(this.OnCancel);
    }

    /// <summary>
    /// Method that opens the dialog and returns the typed line, or null when the user cancelled.
    /// A dialog that is still open is cancelled first.
    /// </summary>
    public Task<String?> AskAsync(String title, String question)
    {
        this._pending?.TrySetResult(null);
        TaskCompletionSource<String?> pending = new();
        this._pending = pending;
        this.Title = title;
        this.Question = question;
        this.Text = String.Empty;
        this.IsOpen = true;
        return pending.Task;
    }

    /// <summary>
    /// Method that closes the dialog and returns the typed line.
    /// </summary>
    private void OnAccept()
    {
        this.Close(this.Text);
    }

    /// <summary>
    /// Method that closes the dialog without a result.
    /// </summary>
    private void OnCancel()
    {
        this.Close(null);
    }

    /// <summary>
    /// Method that closes the dialog and completes the waiting call with the result.
    /// </summary>
    private void Close(String? result)
    {
        TaskCompletionSource<String?>? pending = this._pending;
        this._pending = null;
        this.IsOpen = false;
        pending?.TrySetResult(result);
    }

    /// <summary>
    /// Command to send the typed line.
    /// </summary>
    public RelayCommand OnAcceptCommand { get; }

    /// <summary>
    /// Command to close the dialog without sending.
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
    /// Heading of the dialog: the title of the hub command.
    /// </summary>
    public String Title
    {
        get => this._title;
        private set => this.SetProperty(ref this._title, value);
    }

    /// <summary>
    /// Question the hub command asks.
    /// </summary>
    public String Question
    {
        get => this._question;
        private set => this.SetProperty(ref this._question, value);
    }

    /// <summary>
    /// Typed line.
    /// </summary>
    public String Text
    {
        get => this._text;
        set => this.SetProperty(ref this._text, value);
    }

    private TaskCompletionSource<String?>? _pending;
    private bool _isOpen;
    private String _title = String.Empty;
    private String _question = String.Empty;
    private String _text = String.Empty;
}
