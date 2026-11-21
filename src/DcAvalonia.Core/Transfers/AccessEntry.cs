namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that names one user on the allowed or the blocked list.
/// </summary>
public sealed class AccessEntry
{
    /// <summary>
    /// Nick at the time the user was added.
    /// </summary>
    public String Nick { get; set; } = String.Empty;

    /// <summary>
    /// Name of the hub the user was added on.
    /// </summary>
    public String HubName { get; set; } = String.Empty;

    /// <summary>
    /// Address of the hub. NMDC users are recognised by their nick on this hub.
    /// </summary>
    public String HubAddress { get; set; } = String.Empty;

    /// <summary>
    /// Client ID of an ADC user, which recognises the user on every hub.
    /// </summary>
    public String Cid { get; set; } = String.Empty;

    /// <summary>
    /// IP address the user had when added.
    /// </summary>
    public String Ip { get; set; } = String.Empty;

    /// <summary>
    /// Whether the IP address also recognises the user. Only blocked users use it, to catch a new nick from the same address.
    /// </summary>
    public bool MatchIp { get; set; }

    /// <summary>
    /// Time the user was added.
    /// </summary>
    public DateTime AddedAt { get; set; } = DateTime.Now;
}
