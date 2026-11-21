namespace DcAvalonia.Core.Hubs;

/// <summary>
/// Class that holds the login data for one hub connection.
/// </summary>
public class HubConnectOptions
{
    /// <summary>
    /// Hub address as the user entered it.
    /// </summary>
    public String Address { get; set; } = String.Empty;

    /// <summary>
    /// Nick for this hub. Empty means the nick from the settings.
    /// </summary>
    public String Nick { get; set; } = String.Empty;

    /// <summary>
    /// Password for a registered nick.
    /// </summary>
    public String Password { get; set; } = String.Empty;

    /// <summary>
    /// Description for this hub. Empty means the description from the settings.
    /// </summary>
    public String Description { get; set; } = String.Empty;

    /// <summary>
    /// Text encoding name for an NMDC hub. Empty means the encoding from the settings.
    /// </summary>
    public String Encoding { get; set; } = String.Empty;

    /// <summary>
    /// Whether the hub reconnects after the connection drops.
    /// </summary>
    public bool AutoReconnect { get; set; } = true;
}
