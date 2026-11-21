using DcAvalonia.Core.Net;
using DcAvalonia.Core.Settings;

namespace DcAvalonia.Core.Hubs;

/// <summary>
/// Interface that gives hubs the local identity, share totals and network settings they report.
/// </summary>
public interface IClientContext
{
    /// <summary>
    /// Method that counts the hubs where the local user is a normal user, a registered user and an operator.
    /// </summary>
    (Int32 Normal, Int32 Registered, Int32 Operator) GetHubCounts();

    /// <summary>
    /// Method that sends a UDP datagram from the client UDP port.
    /// </summary>
    Task SendUdpAsync(String host, Int32 port, Byte[] data);

    /// <summary>
    /// Method that returns the TTH roots of all shared hashed files, in base32.
    /// </summary>
    IReadOnlyList<String> GetSharedTths();

    /// <summary>
    /// Method that returns the description other users see, with the text from the settings added after it.
    /// </summary>
    String FormatDescription(String description);

    /// <summary>
    /// Whether the client tag only carries the client name and version.
    /// </summary>
    bool UseMinimalTag { get; }

    /// <summary>
    /// Default nick.
    /// </summary>
    String Nick { get; }

    /// <summary>
    /// Default description.
    /// </summary>
    String Description { get; }

    /// <summary>
    /// E-mail.
    /// </summary>
    String Email { get; }

    /// <summary>
    /// Shared bytes of hashed files.
    /// </summary>
    Int64 ShareSize { get; }

    /// <summary>
    /// Number of shared hashed files.
    /// </summary>
    Int32 SharedFiles { get; }

    /// <summary>
    /// Number of upload slots.
    /// </summary>
    Int32 UploadSlots { get; }

    /// <summary>
    /// Number of free upload slots.
    /// </summary>
    Int32 FreeSlots { get; }

    /// <summary>
    /// Connection mode.
    /// </summary>
    ConnectionMode Mode { get; }

    /// <summary>
    /// TCP port in use.
    /// </summary>
    Int32 TcpPort { get; }

    /// <summary>
    /// UDP port in use.
    /// </summary>
    Int32 UdpPort { get; }

    /// <summary>
    /// External IP address from the settings, or empty.
    /// </summary>
    String ExternalIp { get; }

    /// <summary>
    /// Public IPv4 address that a connected hub reported for this client, in an NMDC $UserIP line or in the I4 field of the own ADC
    /// INF, or empty. It is the address other users on the internet reach, also on hubs that do not report it.
    /// </summary>
    String ReportedIp { get; }

    /// <summary>
    /// Private ID in base32.
    /// </summary>
    String Pid { get; }

    /// <summary>
    /// Client ID in base32.
    /// </summary>
    String Cid { get; }

    /// <summary>
    /// Default NMDC text encoding name.
    /// </summary>
    String DefaultNmdcEncoding { get; }

    /// <summary>
    /// Client name sent to hubs.
    /// </summary>
    String ClientName { get; }

    /// <summary>
    /// Client name without spaces, used in the NMDC tag and the lock Pk value.
    /// </summary>
    String ClientTag { get; }

    /// <summary>
    /// Client version sent to hubs.
    /// </summary>
    String ClientVersion { get; }

    /// <summary>
    /// Whether file data is compressed with zlib on peer connections when the other client supports it.
    /// </summary>
    bool CompressTransfers { get; }

    /// <summary>
    /// Whether a direct connection is tried when both sides are in passive mode (NAT traversal).
    /// </summary>
    bool AllowNatTraversal { get; }

    /// <summary>
    /// Whether searches of passive users who announce NAT traversal are answered while this client is passive too.
    /// </summary>
    bool AnswerPassiveSearchesWithNatTraversal { get; }

    /// <summary>
    /// Whether hubs may send groups of lines compressed with zlib.
    /// </summary>
    bool AllowHubCompression { get; }

    /// <summary>
    /// Whether an ADC hub that asks for it gets a bloom filter over the hashes of the shared files.
    /// </summary>
    bool SendBloomFilter { get; }

    /// <summary>
    /// Whether hubs may define their own menu entries.
    /// </summary>
    bool AllowHubUserCommands { get; }

    /// <summary>
    /// Whether private messages may go over a direct encrypted connection with the other client (the ADC extension CCPM).
    /// </summary>
    bool AllowPeerChat { get; }

    /// <summary>
    /// Whether blocks of files that are still downloading are offered to other users (partial file sharing).
    /// </summary>
    bool SharePartialFiles { get; }

    /// <summary>
    /// Whether the client takes part in the DHT.
    /// </summary>
    bool UsesDht { get; }

    /// <summary>
    /// Whether other clients can open connections to this client over IPv6. This needs active mode set by hand,
    /// because a port the router opened with NAT-PMP or UPnP leads to the IPv4 address only.
    /// </summary>
    bool AcceptsIpv6Connections { get; }

    /// <summary>
    /// Certificate and key for encrypted connections with other clients, or null when these connections are turned off in the settings.
    /// </summary>
    TlsIdentity? TlsIdentity { get; }
}
