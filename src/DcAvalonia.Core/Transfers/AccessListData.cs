namespace DcAvalonia.Core.Transfers;

/// <summary>
/// Class that holds the allowed and the blocked users as they are stored in access.json.
/// </summary>
public sealed class AccessListData
{
    /// <summary>
    /// Users who may browse and download when only allowed users may.
    /// </summary>
    public List<AccessEntry> Allowed { get; set; } = [];

    /// <summary>
    /// Users who may never browse or download.
    /// </summary>
    public List<AccessEntry> Blocked { get; set; } = [];
}
