using DcAvalonia.Core.Hubs;

namespace DcAvalonia.Core.Search;

/// <summary>
/// Class that holds one search result from another user.
/// </summary>
public class SearchResult
{
    /// <summary>
    /// Hub of the user who sent the result.
    /// </summary>
    public IHub? Hub { get; set; }

    /// <summary>
    /// Nick of the user who sent the result.
    /// </summary>
    public String Nick { get; set; } = String.Empty;

    /// <summary>
    /// CID of the user on ADC hubs. Empty on NMDC hubs.
    /// </summary>
    public String Cid { get; set; } = String.Empty;

    /// <summary>
    /// Virtual path with '/' separators and no leading separator.
    /// </summary>
    public String Path { get; set; } = String.Empty;

    /// <summary>
    /// Size in bytes. Zero for folders on NMDC.
    /// </summary>
    public Int64 Size { get; set; }

    /// <summary>
    /// TTH in base32. Empty for folders.
    /// </summary>
    public String Tth { get; set; } = String.Empty;

    /// <summary>
    /// Free upload slots of the user.
    /// </summary>
    public Int32 FreeSlots { get; set; }

    /// <summary>
    /// Total upload slots of the user, or zero when unknown.
    /// </summary>
    public Int32 TotalSlots { get; set; }

    /// <summary>
    /// Whether the result is a folder.
    /// </summary>
    public bool IsDirectory { get; set; }

    /// <summary>
    /// ADC token of the search the result belongs to. Empty on NMDC.
    /// </summary>
    public String Token { get; set; } = String.Empty;

    /// <summary>
    /// Last path segment.
    /// </summary>
    public String FileName
    {
        get
        {
            String trimmed = this.Path.TrimEnd('/');
            Int32 index = trimmed.LastIndexOf('/');
            return index < 0 ? trimmed : trimmed.Substring(index + 1);
        }
    }
}
