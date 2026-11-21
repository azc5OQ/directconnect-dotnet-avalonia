using CommunityToolkit.Mvvm.Input;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that holds the dialog that asks the user to confirm an action, with a confirm and a cancel button.
/// </summary>
public sealed class ConfirmDialogViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that creates the commands.
    /// </summary>
    public ConfirmDialogViewModel()
    {
        this.OnConfirmCommand = new(this.OnConfirm);
        this.OnCancelCommand = new(this.OnCancel);
    }

    /// <summary>
    /// Method that opens the dialog and returns true when the user confirmed. A dialog that is still open is cancelled first.
    /// </summary>
    public Task<bool> AskAsync(String title, String text, String confirmText)
    {
        this._pending?.TrySetResult(false);
        TaskCompletionSource<bool> pending = new();
        this._pending = pending;
        this.Title = title;
        this.Text = text;
        this.ConfirmText = confirmText;
        this.IsOpen = true;
        return pending.Task;
    }

    /// <summary>
    /// Method that closes the dialog with the answer yes. The Enter key reaches it also while the dialog is closed, so it does nothing then.
    /// </summary>
    private void OnConfirm()
    {
        if (this.IsOpen)
        {
            this.Close(true);
        }
    }

    /// <summary>
    /// Method that closes the dialog with the answer no.
    /// </summary>
    private void OnCancel()
    {
        if (this.IsOpen)
        {
            this.Close(false);
        }
    }

    /// <summary>
    /// Method that closes the dialog and completes the waiting call with the answer.
    /// </summary>
    private void Close(bool result)
    {
        TaskCompletionSource<bool>? pending = this._pending;
        this._pending = null;
        this.IsOpen = false;
        pending?.TrySetResult(result);
    }

    /// <summary>
    /// Command to confirm.
    /// </summary>
    public RelayCommand OnConfirmCommand { get; }

    /// <summary>
    /// Command to close the dialog without the action.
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
    /// Heading of the dialog.
    /// </summary>
    public String Title
    {
        get => this._title;
        private set => this.SetProperty(ref this._title, value);
    }

    /// <summary>
    /// Text that describes what the action does.
    /// </summary>
    public String Text
    {
        get => this._text;
        private set => this.SetProperty(ref this._text, value);
    }

    /// <summary>
    /// Label of the confirm button.
    /// </summary>
    public String ConfirmText
    {
        get => this._confirmText;
        private set => this.SetProperty(ref this._confirmText, value);
    }

    private TaskCompletionSource<bool>? _pending;
    private bool _isOpen;
    private String _title = String.Empty;
    private String _text = String.Empty;
    private String _confirmText = String.Empty;
}
