namespace DcAvalonia.Core.Common;

/// <summary>
/// Enum that names the kinds of links the client opens.
/// </summary>
public enum DcLinkKind
{
    /// <summary>
    /// A hub address: dchub://, nmdc://, nmdcs://, adc:// or adcs://.
    /// </summary>
    Hub,

    /// <summary>
    /// A magnet link with a TTH: magnet:?xt=urn:tree:tiger:...
    /// </summary>
    Magnet,
}

/// <summary>
/// Class that reads a link given on the command line, pasted or dropped on the window, or handed over by a second start of the client.
/// </summary>
public sealed class DcLink
{
    /// <summary>
    /// Method that returns the link in the text, or null when the text is not a hub address or a magnet link with a TTH.
    /// Spaces, quotes and angle brackets around the link are ignored. A hub address keeps its keyprint and loses any path.
    /// </summary>
    public static DcLink? Parse(String? text)
    {
        if (text == null)
        {
            return null;
        }
        String trimmed = text.Trim().Trim('"', '\'', '<', '>').Trim();
        if (trimmed.Length == 0 || trimmed.Length > MaxLength)
        {
            return null;
        }
        bool isMagnet = trimmed.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase);
        if (isMagnet)
        {
            MagnetLink? magnet = MagnetLink.Parse(trimmed);
            return magnet == null ? null : new DcLink(DcLinkKind.Magnet, String.Empty, magnet);
        }
        Int32 schemeEnd = trimmed.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd <= 0)
        {
            return null;
        }
        String scheme = trimmed.Substring(0, schemeEnd).ToLowerInvariant();
        bool isHub = _hubSchemes.Contains(scheme);
        if (!isHub)
        {
            return null;
        }
        Hubs.HubAddress? address = Hubs.HubAddress.Parse(trimmed);
        if (address == null || address.Host.Length == 0)
        {
            return null;
        }
        return new DcLink(DcLinkKind.Hub, address.ToString(), null);
    }

    /// <summary>
    /// Constructor that stores the parts of the link.
    /// </summary>
    private DcLink(DcLinkKind kind, String hubAddress, MagnetLink? magnet)
    {
        this.Kind = kind;
        this.HubAddress = hubAddress;
        this.Magnet = magnet;
    }

    /// <summary>
    /// Kind of the link.
    /// </summary>
    public DcLinkKind Kind { get; }

    /// <summary>
    /// Hub address in the form the client uses, for a hub link. Empty for a magnet link.
    /// </summary>
    public String HubAddress { get; }

    /// <summary>
    /// The magnet link, for a magnet link. Null for a hub link.
    /// </summary>
    public MagnetLink? Magnet { get; }

    /// <summary>
    /// Longest text that is read as a link.
    /// </summary>
    public const Int32 MaxLength = 2048;

    private static readonly HashSet<String> _hubSchemes = ["dchub", "nmdc", "nmdcs", "adc", "adcs"];
}
