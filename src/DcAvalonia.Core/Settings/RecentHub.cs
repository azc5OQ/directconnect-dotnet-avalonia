namespace DcAvalonia.Core.Settings;

/// <summary>
/// Class that remembers a hub the user logged in to, so it can be opened again after it left the public hub lists.
/// </summary>
public class RecentHub
{
    /// <summary>
    /// Hub address.
    /// </summary>
    public String Address { get; set; } = String.Empty;

    /// <summary>
    /// Hub name at the last login.
    /// </summary>
    public String Name { get; set; } = String.Empty;

    /// <summary>
    /// Hub topic at the last login.
    /// </summary>
    public String Description { get; set; } = String.Empty;

    /// <summary>
    /// Local time of the last login.
    /// </summary>
    public DateTime LastConnected { get; set; }
}
