using DcAvalonia.Core.Common;
using DcAvalonia.Core.HubList;

namespace DcAvalonia.App.ViewModels;

/// <summary>
/// Class that shows one public hub in the Explore table, with sizes formatted for display.
/// </summary>
public class PublicHubRow
{
    /// <summary>
    /// Constructor that copies the hub list entry.
    /// </summary>
    public PublicHubRow(PublicHubEntry entry)
    {
        this.Entry = entry;
        this.SearchText = $"{entry.Name} {entry.Description} {entry.Address} {entry.Country}".ToLowerInvariant();
    }

    /// <summary>
    /// The hub list entry.
    /// </summary>
    public PublicHubEntry Entry { get; }

    /// <summary>
    /// Hub name.
    /// </summary>
    public String Name => this.Entry.Name;

    /// <summary>
    /// Hub description.
    /// </summary>
    public String Description => this.Entry.Description;

    /// <summary>
    /// Hub address.
    /// </summary>
    public String Address => this.Entry.Address;

    /// <summary>
    /// Country of the hub.
    /// </summary>
    public String Country => this.Entry.Country;

    /// <summary>
    /// Number of users.
    /// </summary>
    public Int32 Users => this.Entry.Users;

    /// <summary>
    /// Total share in bytes, used for sorting.
    /// </summary>
    public Int64 Shared => this.Entry.Shared;

    /// <summary>
    /// Total share for display.
    /// </summary>
    public String SharedText => this.Entry.Shared > 0 ? ByteSize.Format(this.Entry.Shared) : String.Empty;

    /// <summary>
    /// Minimum share in bytes, used for sorting.
    /// </summary>
    public Int64 MinShare => this.Entry.MinShare;

    /// <summary>
    /// Minimum share for display.
    /// </summary>
    public String MinShareText => this.Entry.MinShare > 0 ? ByteSize.Format(this.Entry.MinShare) : "None";

    /// <summary>
    /// Protocol of the hub address.
    /// </summary>
    public String Protocol => this.Entry.Address.StartsWith("adc", StringComparison.OrdinalIgnoreCase) ? "ADC" : "NMDC";

    /// <summary>
    /// Lower case text used by the filter box.
    /// </summary>
    public String SearchText { get; }
}
