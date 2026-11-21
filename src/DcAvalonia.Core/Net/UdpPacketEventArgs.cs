using System.Net;

namespace DcAvalonia.Core.Net;

/// <summary>
/// Class that carries one received UDP packet.
/// </summary>
public class UdpPacketEventArgs : EventArgs
{
    /// <summary>
    /// Constructor that stores the packet data and the sender.
    /// </summary>
    public UdpPacketEventArgs(Byte[] data, IPEndPoint sender)
    {
        this.Data = data;
        this.Sender = sender;
    }

    /// <summary>
    /// Packet payload.
    /// </summary>
    public Byte[] Data { get; }

    /// <summary>
    /// Address that sent the packet.
    /// </summary>
    public IPEndPoint Sender { get; }
}
