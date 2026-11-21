namespace DcAvalonia.Core.Hubs;

/// <summary>
/// Enum that names the places in the window for which a hub defines a command. A command can name several.
/// The values are the ones both protocols send.
/// </summary>
[Flags]
public enum UserCommandContext
{
    /// <summary>
    /// No place.
    /// </summary>
    None = 0,

    /// <summary>
    /// The menu of the hub itself.
    /// </summary>
    Hub = 1,

    /// <summary>
    /// The menu of a user in the user list.
    /// </summary>
    User = 2,

    /// <summary>
    /// The menu of a search result.
    /// </summary>
    Search = 4,

    /// <summary>
    /// The menu of a file in a file list.
    /// </summary>
    FileList = 8,

    /// <summary>
    /// Every place.
    /// </summary>
    All = Hub | User | Search | FileList,
}
