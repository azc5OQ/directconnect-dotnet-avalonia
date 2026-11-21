using System.Net;
using System.Net.Sockets;
using DcAvalonia.Core.Common;

namespace DcAvalonia.Core.Net;

/// <summary>
/// Class that listens on the TCP port for peer connections and on the UDP port for search results.
/// </summary>
public sealed class Listener : IAsyncDisposable
{
    /// <summary>
    /// Method that binds both ports and starts accepting. A port of zero lets the system pick a free port.
    /// </summary>
    public void Start(Int32 tcpPort, Int32 udpPort)
    {
        this._cancellation = new CancellationTokenSource();
        this._tcpListener = new TcpListener(IPAddress.IPv6Any, tcpPort);
        this._tcpListener.Server.DualMode = true;
        this._tcpListener.Start();
        this.TcpPort = ((IPEndPoint)this._tcpListener.LocalEndpoint).Port;
        Socket udpSocket = new(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp)
        {
            DualMode = true,
        };
        udpSocket.Bind(new IPEndPoint(IPAddress.IPv6Any, udpPort));
        this._udpSocket = udpSocket;
        this.UdpPort = ((IPEndPoint)udpSocket.LocalEndPoint!).Port;
        CancellationToken token = this._cancellation.Token;
        this._tcpTask = Task.Run(() => this.AcceptLoopAsync(token));
        this._udpTask = Task.Run(() => this.ReceiveLoopAsync(token));
        AppLog.Info($"Listening on TCP {this.TcpPort} and UDP {this.UdpPort}");
    }

    /// <summary>
    /// Method that stops both listeners.
    /// </summary>
    public async Task StopAsync()
    {
        if (this._cancellation == null)
        {
            return;
        }
        this._cancellation.Cancel();
        this._tcpListener?.Stop();
        this._udpSocket?.Dispose();
        List<Task> tasks = [];
        if (this._tcpTask != null)
        {
            tasks.Add(this._tcpTask);
        }
        if (this._udpTask != null)
        {
            tasks.Add(this._udpTask);
        }
        try
        {
            await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or TimeoutException or SocketException or ObjectDisposedException)
        {
            // The loops end with these exceptions when their sockets close, which is the normal stop path.
        }
        this._cancellation.Dispose();
        this._cancellation = null;
        this._tcpListener = null;
        this._udpSocket = null;
    }

    /// <summary>
    /// Method that sends one UDP datagram, used for active search results.
    /// </summary>
    public async Task SendUdpAsync(String host, Int32 port, Byte[] data)
    {
        try
        {
            Socket? socket = this._udpSocket;
            if (socket == null)
            {
                using UdpClient client = new();
                await client.SendAsync(data, data.Length, host, port).ConfigureAwait(false);
                return;
            }
            IPAddress[] addresses = await Dns.GetHostAddressesAsync(host).ConfigureAwait(false);
            if (addresses.Length == 0)
            {
                return;
            }
            IPAddress address = addresses[0];
            if (address.AddressFamily == AddressFamily.InterNetwork)
            {
                address = address.MapToIPv6();
            }
            await socket.SendToAsync(data, SocketFlags.None, new IPEndPoint(address, port)).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            AppLog.Warn($"UDP send to {host}:{port} failed: {exception.Message}");
        }
    }

    /// <summary>
    /// Method that stops the listeners.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await this.StopAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Method that accepts TCP connections until the listener stops.
    /// </summary>
    private async Task AcceptLoopAsync(CancellationToken token)
    {
        TcpListener? listener = this._tcpListener;
        if (listener == null)
        {
            return;
        }
        while (!token.IsCancellationRequested)
        {
            Socket socket;
            try
            {
                socket = await listener.AcceptSocketAsync(token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }
            this.ConnectionAccepted?.Invoke(this, socket);
        }
    }

    /// <summary>
    /// Method that receives UDP packets until the listener stops.
    /// </summary>
    private async Task ReceiveLoopAsync(CancellationToken token)
    {
        Socket? socket = this._udpSocket;
        if (socket == null)
        {
            return;
        }
        Byte[] buffer = new Byte[65536];
        EndPoint anyEndPoint = new IPEndPoint(IPAddress.IPv6Any, 0);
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
                // Windows reports ICMP port unreachable from an earlier send as an error on the next receive.
                AppLog.Warn($"UDP receive error {exception.SocketErrorCode}");
                continue;
            }
            Byte[] data = buffer.AsSpan(0, result.ReceivedBytes).ToArray();
            IPEndPoint sender = (IPEndPoint)result.RemoteEndPoint;
            this.UdpReceived?.Invoke(this, new UdpPacketEventArgs(data, sender));
        }
    }

    /// <summary>
    /// Event raised for each accepted TCP connection. The handler owns the socket.
    /// </summary>
    public event EventHandler<Socket>? ConnectionAccepted;

    /// <summary>
    /// Event raised for each received UDP packet.
    /// </summary>
    public event EventHandler<UdpPacketEventArgs>? UdpReceived;

    /// <summary>
    /// TCP port in use, valid after Start.
    /// </summary>
    public Int32 TcpPort { get; private set; }

    /// <summary>
    /// UDP port in use, valid after Start.
    /// </summary>
    public Int32 UdpPort { get; private set; }

    private TcpListener? _tcpListener;
    private Socket? _udpSocket;
    private CancellationTokenSource? _cancellation;
    private Task? _tcpTask;
    private Task? _udpTask;
}
