namespace DcAvalonia.Core.Settings;

/// <summary>
/// Class that holds one favorite hub with its own login data.
/// </summary>
public class FavoriteHub
{
    /// <summary>
    /// Name shown in the favorites list.
    /// </summary>
    public String Name { get; set; } = String.Empty;

    /// <summary>
    /// Hub address, for example dchub://hub.example.com:411 or adcs://hub.example.com:1511.
    /// </summary>
    public String Address { get; set; } = String.Empty;

    /// <summary>
    /// Description of the hub.
    /// </summary>
    public String Description { get; set; } = String.Empty;

    /// <summary>
    /// Nick for this hub. Empty means the nick from the settings.
    /// </summary>
    public String Nick { get; set; } = String.Empty;

    /// <summary>
    /// Password for a registered nick.
    /// </summary>
    public String Password { get; set; } = String.Empty;

    /// <summary>
    /// Text encoding for an NMDC hub. Empty means the encoding from the settings.
    /// </summary>
    public String Encoding { get; set; } = String.Empty;

    /// <summary>
    /// Whether the hub is opened when the application starts.
    /// </summary>
    public bool AutoConnect { get; set; }
}
