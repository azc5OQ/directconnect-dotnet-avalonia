using DcAvalonia.Core.Common;
using DcAvalonia.Core.Hubs;

namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that holds one other client of the DHT: its client ID, address and UDP port, the UDP key it gave this client,
/// and the user entry the transfer code uses for it.
/// </summary>
public sealed class DhtNode
{
    /// <summary>
    /// Constructor that stores the client ID and the address and creates the user entry.
    /// </summary>
    public DhtNode(String cid, String ip, Int32 udpPort)
    {
        this.Cid = cid;
        this.CidBytes = Base32.Decode(cid);
        this.Ip = ip;
        this.UdpPort = udpPort;
        this.User = new HubUser
        {
            Key = cid,
            Cid = cid,
            Nick = cid.Substring(0, Math.Min(8, cid.Length)),
            Ip = ip,
            IsModeKnown = false,
        };
    }

    /// <summary>
    /// Client ID in base32.
    /// </summary>
    public String Cid { get; }

    /// <summary>
    /// Client ID as bytes.
    /// </summary>
    public Byte[] CidBytes { get; }

    /// <summary>
    /// IPv4 address of the node.
    /// </summary>
    public String Ip { get; set; }

    /// <summary>
    /// UDP port of the DHT of the node.
    /// </summary>
    public Int32 UdpPort { get; set; }

    /// <summary>
    /// UDP key the node sent (field UK). Packets to the node are encrypted with it. Null when none is known.
    /// </summary>
    public Byte[]? UdpKey { get; set; }

    /// <summary>
    /// Own external address at the time the node sent its UDP key. The node made the key for that address, so the key is used
    /// only while the address is the same.
    /// </summary>
    public String UdpKeyAddress { get; set; } = String.Empty;

    /// <summary>
    /// How sure the client is that the node is reachable: 0 when it answered recently, one more for each check it did not answer,
    /// 2 for nodes from a node list, 3 for nodes another node only named in a search answer. DhtOptions.RemovedNodeType removes it.
    /// </summary>
    public Int32 Type { get; set; } = 3;

    /// <summary>
    /// Local time of the last packet from the node.
    /// </summary>
    public DateTime LastSeen { get; set; } = DateTime.MinValue;

    /// <summary>
    /// Whether both clients exchanged INF with the flag for a connection (TY2). Connection requests are sent and accepted only then.
    /// </summary>
    public bool IsOnline { get; set; }

    /// <summary>
    /// User entry of the node, as the download and upload code uses it.
    /// </summary>
    public HubUser User { get; }
}
