using CommunityToolkit.Mvvm.Input;
using DcAvalonia.App.Services;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that holds the dialog that shows the details of a hub or of a user as lines of "name: value".
/// The context menus open it with View info.
/// </summary>
public sealed class InfoDialogViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that creates the commands.
    /// </summary>
    public InfoDialogViewModel()
    {
        this.OnCloseCommand = new(this.OnClose);
        this.OnCopyCommand = new(this.OnCopyAsync);
    }

    /// <summary>
    /// Method that opens the dialog with a heading and the lines to show. Lines whose value is empty are left out.
    /// </summary>
    public void Open(String title, IEnumerable<(String Name, String Value)> lines)
    {
        IEnumerable<String> shown = lines
            .Where(line => !String.IsNullOrWhiteSpace(line.Value))
            .Select(line => $"{line.Name}: {line.Value}");
        this.Title = title;
        this.Text = String.Join("\n", shown);
        this.IsOpen = true;
    }

    /// <summary>
    /// Method that closes the dialog.
    /// </summary>
    private void OnClose()
    {
        this.IsOpen = false;
    }

    /// <summary>
    /// Method that copies the shown lines to the clipboard.
    /// </summary>
    private async Task OnCopyAsync()
    {
        await StorageService.CopyTextAsync(this.Text);
    }

    /// <summary>
    /// Command to close the dialog.
    /// </summary>
    public RelayCommand OnCloseCommand { get; }

    /// <summary>
    /// Command to copy the shown lines to the clipboard.
    /// </summary>
    public AsyncRelayCommand OnCopyCommand { get; }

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
    /// Lines of the dialog, one "name: value" per line.
    /// </summary>
    public String Text
    {
        get => this._text;
        private set => this.SetProperty(ref this._text, value);
    }

    private bool _isOpen;
    private String _title = String.Empty;
    private String _text = String.Empty;
}
