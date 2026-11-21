using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using DcAvalonia.Core.Common;
using DcAvalonia.Core.Net;

namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that sends and receives the UDP packets of the DHT on its own IPv4 port. Outgoing packets wait in a queue and leave
/// at most one every 5 milliseconds, so a search that asks many nodes does not send a burst the router drops.
/// </summary>
internal sealed class DhtSocket : IAsyncDisposable
{
    /// <summary>
    /// Method that opens the port. When it is in use, a free port is taken instead and the log says so.
    /// </summary>
    public void Start(Int32 port)
    {
        Socket socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.Bind(new IPEndPoint(IPAddress.Any, port));
        }
        catch (SocketException exception)
        {
            AppLog.Warn($"DHT: UDP port {port} cannot be used ({exception.SocketErrorCode}), a free port is used instead");
            socket.Bind(new IPEndPoint(IPAddress.Any, 0));
        }
        if (OperatingSystem.IsWindows())
        {
            // Windows reports an ICMP "port unreachable" for an earlier packet as an error of the next receive and can close the socket for it.
            // The control code SIO_UDP_CONNRESET with the value 0 turns that off.
            const Int32 udpConnectionReset = -1744830452;
            socket.IOControl(udpConnectionReset, [0, 0, 0, 0], null);
        }
        this._socket = socket;
        this.Port = ((IPEndPoint)socket.LocalEndPoint!).Port;
        this._cancellation = new CancellationTokenSource();
        CancellationToken token = this._cancellation.Token;
        this._receiveTask = Task.Run(() => this.ReceiveLoopAsync(socket, token));
        this._sendTask = Task.Run(() => this.SendLoopAsync(socket, token));
    }

    /// <summary>
    /// Method that puts a packet into the send queue.
    /// </summary>
    public void Send(Byte[] data, IPEndPoint target)
    {
        this._queue.Writer.TryWrite((data, target));
    }

    /// <summary>
    /// Method that closes the port and ends both loops.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        this._cancellation?.Cancel();
        this._socket?.Dispose();
        List<Task> tasks = [];
        if (this._receiveTask != null)
        {
            tasks.Add(this._receiveTask);
        }
        if (this._sendTask != null)
        {
            tasks.Add(this._sendTask);
        }
        try
        {
            await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or TimeoutException or SocketException or ObjectDisposedException)
        {
            // The loops end with these exceptions when the socket closes.
        }
        this._cancellation?.Dispose();
        this._cancellation = null;
        this._socket = null;
    }

    /// <summary>
    /// Method that reads packets until the socket closes and raises PacketReceived for each.
    /// </summary>
    private async Task ReceiveLoopAsync(Socket socket, CancellationToken token)
    {
        Byte[] buffer = new Byte[65536];
        EndPoint anyEndPoint = new IPEndPoint(IPAddress.Any, 0);
        while (!token.IsCancellationRequested)
        {
            SocketReceiveFromResult result;
            try
            {
                result = await socket.ReceiveFromAsync(buffer, SocketFlags.None, anyEndPoint, token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException exception)
            {
                AppLog.Debug($"DHT: UDP receive error {exception.SocketErrorCode}");
                continue;
            }
            Byte[] data = buffer.AsSpan(0, result.ReceivedBytes).ToArray();
            try
            {
                this.PacketReceived?.Invoke(this, new UdpPacketEventArgs(data, (IPEndPoint)result.RemoteEndPoint));
            }
            catch (Exception exception)
            {
                AppLog.Error("DHT: handling a packet failed", exception);
            }
        }
    }

    /// <summary>
    /// Method that sends the queued packets with a pause of 5 milliseconds between two packets.
    /// </summary>
    private async Task SendLoopAsync(Socket socket, CancellationToken token)
    {
        try
        {
            while (await this._queue.Reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                (Byte[] Data, IPEndPoint Target) packet = default;
                while (this._queue.Reader.TryRead(out packet))
                {
                    try
                    {
                        await socket.SendToAsync(packet.Data, SocketFlags.None, packet.Target, token).ConfigureAwait(false);
                    }
                    catch (SocketException exception)
                    {
                        AppLog.Debug($"DHT: UDP send to {packet.Target} failed: {exception.SocketErrorCode}");
                    }
                    await Task.Delay(5, token).ConfigureAwait(false);
                }
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            // The socket closed.
        }
    }

    /// <summary>
    /// Event raised for each received packet, on the receive loop.
    /// </summary>
    public event EventHandler<UdpPacketEventArgs>? PacketReceived;

    /// <summary>
    /// UDP port the socket uses.
    /// </summary>
    public Int32 Port { get; private set; }

    private readonly Channel<(Byte[] Data, IPEndPoint Target)> _queue = Channel.CreateBounded<(Byte[] Data, IPEndPoint Target)>(new BoundedChannelOptions(2000) { FullMode = BoundedChannelFullMode.DropOldest });
    private Socket? _socket;
    private CancellationTokenSource? _cancellation;
    private Task? _receiveTask;
    private Task? _sendTask;
}
