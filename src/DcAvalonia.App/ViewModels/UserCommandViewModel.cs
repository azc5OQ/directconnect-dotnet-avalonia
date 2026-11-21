using CommunityToolkit.Mvvm.Input;
using DcAvalonia.Core.Hubs;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that holds one menu entry a hub defined, for the menu of a user or of the hub.
/// </summary>
public sealed class UserCommandViewModel : ViewModelBase
{
    /// <summary>
    /// Constructor that stores the command and the method that sends it.
    /// </summary>
    public UserCommandViewModel(UserCommand command, Func<UserCommand, Task> run)
    {
        this.Command = command;
        this.OnRunCommand = new(() => run(command));
    }

    /// <summary>
    /// Command to send the hub command.
    /// </summary>
    public AsyncRelayCommand OnRunCommand { get; }

    /// <summary>
    /// Command the hub defined.
    /// </summary>
    public UserCommand Command { get; }

    /// <summary>
    /// Title of the menu entry.
    /// </summary>
    public String Title => this.Command.Title;

    /// <summary>
    /// Text the entry sends to the hub, before its placeholders are replaced. The tooltip shows it.
    /// </summary>
    public String Text => this.Command.Text;
}
