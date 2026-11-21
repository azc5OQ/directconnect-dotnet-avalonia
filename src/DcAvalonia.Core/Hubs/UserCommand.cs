namespace DcAvalonia.Core.Hubs;

/// <summary>
/// Class that holds one menu entry a hub defined (NMDC $UserCommand, ADC CMD). Choosing the entry sends its text to the hub
/// after the placeholders in it are replaced, for example %[nick] by the nick of the selected user.
/// </summary>
public class UserCommand
{
    /// <summary>
    /// Title of the menu entry. The parts of a title with sub-menus are joined with " / ".
    /// </summary>
    public required String Title { get; init; }

    /// <summary>
    /// Text that is sent to the hub, with placeholders of the form %[name].
    /// </summary>
    public required String Text { get; init; }

    /// <summary>
    /// Places in the window the hub defined the entry for.
    /// </summary>
    public UserCommandContext Contexts { get; set; }

    /// <summary>
    /// Whether the hub asked that the command is sent once per user when several users are selected.
    /// </summary>
    public bool IsOncePerUser { get; init; }
}
