namespace DcAvalonia.Core.Hubs;

/// <summary>
/// Class that holds what a hub reports about one user. Hubs update the object in place.
/// </summary>
public class HubUser
{
    /// <summary>
    /// Key of the user inside its hub: the nick on NMDC hubs and the SID on ADC hubs.
    /// </summary>
    public String Key { get; set; } = String.Empty;

    /// <summary>
    /// Nick of the user.
    /// </summary>
    public String Nick { get; set; } = String.Empty;

    /// <summary>
    /// Session ID on ADC hubs. Empty on NMDC hubs.
    /// </summary>
    public String Sid { get; set; } = String.Empty;

    /// <summary>
    /// Client ID in base32 on ADC hubs. Empty on NMDC hubs.
    /// </summary>
    public String Cid { get; set; } = String.Empty;

    /// <summary>
    /// Description the user set.
    /// </summary>
    public String Description { get; set; } = String.Empty;

    /// <summary>
    /// E-mail the user set.
    /// </summary>
    public String Email { get; set; } = String.Empty;

    /// <summary>
    /// Client name and version, for example "DC++ 0.868".
    /// </summary>
    public String Client { get; set; } = String.Empty;

    /// <summary>
    /// Connection speed text from NMDC, for example "100".
    /// </summary>
    public String Connection { get; set; } = String.Empty;

    /// <summary>
    /// Shared bytes.
    /// </summary>
    public Int64 ShareSize { get; set; }

    /// <summary>
    /// Number of shared files.
    /// </summary>
    public Int32 SharedFiles { get; set; }

    /// <summary>
    /// Number of upload slots.
    /// </summary>
    public Int32 Slots { get; set; }

    /// <summary>
    /// Number of free upload slots, or -1 when the hub does not report it.
    /// </summary>
    public Int32 FreeSlots { get; set; } = -1;

    /// <summary>
    /// IP address the hub reports.
    /// </summary>
    public String Ip { get; set; } = String.Empty;

    /// <summary>
    /// UDP port for active search results on ADC hubs.
    /// </summary>
    public Int32 UdpPort { get; set; }

    /// <summary>
    /// IPv6 address the hub reports on ADC hubs, or the one seen on a direct connection. Empty when none is known.
    /// </summary>
    public String Ip6 { get; set; } = String.Empty;

    /// <summary>
    /// UDP port for active search results over IPv6 on ADC hubs.
    /// </summary>
    public Int32 UdpPort6 { get; set; }

    /// <summary>
    /// Address shown for the user: the IPv4 address when it is known, otherwise the IPv6 address.
    /// </summary>
    public String KnownAddress => this.Ip.Length > 0 ? this.Ip : this.Ip6;

    /// <summary>
    /// Whether the user accepts incoming connections at the address this client connects to. On ADC hubs this depends on the
    /// address family: a user who accepts connections over IPv6 only is passive for a client that reaches it over IPv4.
    /// </summary>
    public bool IsActive { get; set; }

    /// <summary>
    /// Whether the user announced on an ADC hub that it accepts connections over IPv4 (TCP4 in the SU field).
    /// </summary>
    public bool AcceptsTcp4 { get; set; }

    /// <summary>
    /// Whether the user announced on an ADC hub that it accepts connections over IPv6 (TCP6 in the SU field).
    /// </summary>
    public bool AcceptsTcp6 { get; set; }

    /// <summary>
    /// Whether the hub told the mode of the user. ADC hubs always do. NMDC hubs do in the client tag (M:A or M:P), and some hubs
    /// that hide the tag put the letter A or P in the field after the description. When the mode is not known, IsActive is false
    /// but the user may be active.
    /// </summary>
    public bool IsModeKnown { get; set; }

    /// <summary>
    /// Whether the user is an operator.
    /// </summary>
    public bool IsOperator { get; set; }

    /// <summary>
    /// Whether the user is a bot.
    /// </summary>
    public bool IsBot { get; set; }

    /// <summary>
    /// Whether the user is away.
    /// </summary>
    public bool IsAway { get; set; }

    /// <summary>
    /// Whether the client of the user accepts encrypted (TLS) connections from other clients.
    /// </summary>
    public bool SupportsTls { get; set; }

    /// <summary>
    /// Whether the client of the user announces NAT traversal: when both sides are in passive mode, both open a connection
    /// to each other at the same time from the port of their hub connection, which some routers let through.
    /// </summary>
    public bool SupportsNatTraversal { get; set; }

    /// <summary>
    /// Whether the client of the user announces CCPM on an ADC hub: it accepts private messages over a direct encrypted connection.
    /// </summary>
    public bool SupportsPeerChat { get; set; }

    /// <summary>
    /// Keyprint of the TLS certificate the user announced on an ADC hub, in the form "SHA256/base32". Empty when none was announced.
    /// </summary>
    public String Keyprint { get; set; } = String.Empty;

    /// <summary>
    /// Whether this entry is the local user.
    /// </summary>
    public bool IsSelf { get; set; }
}
