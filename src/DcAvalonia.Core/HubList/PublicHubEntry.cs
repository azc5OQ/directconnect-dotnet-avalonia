namespace DcAvalonia.Core.HubList;

/// <summary>
/// Class that holds one hub from a public hub list.
/// </summary>
public class PublicHubEntry
{
    /// <summary>
    /// Hub name.
    /// </summary>
    public String Name { get; set; } = String.Empty;

    /// <summary>
    /// Hub address.
    /// </summary>
    public String Address { get; set; } = String.Empty;

    /// <summary>
    /// Hub description.
    /// </summary>
    public String Description { get; set; } = String.Empty;

    /// <summary>
    /// Country of the hub.
    /// </summary>
    public String Country { get; set; } = String.Empty;

    /// <summary>
    /// Number of users the list reports.
    /// </summary>
    public Int32 Users { get; set; }

    /// <summary>
    /// Total share of the hub in bytes.
    /// </summary>
    public Int64 Shared { get; set; }

    /// <summary>
    /// Minimum share a user needs in bytes.
    /// </summary>
    public Int64 MinShare { get; set; }

    /// <summary>
    /// Minimum number of upload slots a user needs.
    /// </summary>
    public Int32 MinSlots { get; set; }

    /// <summary>
    /// Maximum number of users the hub allows.
    /// </summary>
    public Int32 MaxUsers { get; set; }

    /// <summary>
    /// Reliability in percent, as the list reports it.
    /// </summary>
    public Double Reliability { get; set; }
}
