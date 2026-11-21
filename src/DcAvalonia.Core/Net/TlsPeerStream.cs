using System.Buffers;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto.Impl.BC;

namespace DcAvalonia.Core.Net;

/// <summary>
/// Class that encrypts a connection between two clients with TLS. The TLS library works on byte arrays without doing network calls itself:
/// received bytes are handed to it and it returns the decrypted data, data to send is handed to it and it returns the encrypted bytes.
/// This stream moves those bytes between the library and the network stream with asynchronous calls.
/// The private key stays in memory, so nothing is put into a key store of the operating system.
/// </summary>
internal sealed class TlsPeerStream : Stream
{
    /// <summary>
    /// Constructor that stores the network stream and the TLS state of one connection.
    /// </summary>
    private TlsPeerStream(Stream inner, TlsProtocol protocol)
    {
        this._inner = inner;
        this._protocol = protocol;
    }

    /// <summary>
    /// Method that runs the TLS handshake as the side that opened the connection. expectedKeyprint is the keyprint the other client
    /// must present, or null to accept any certificate.
    /// </summary>
    public static async Task<TlsPeerStream> ConnectAsync(Stream inner, TlsIdentity identity, String? expectedKeyprint, CancellationToken cancellationToken)
    {
        PeerTlsClient client = new(new PeerTlsCrypto(), identity, expectedKeyprint);
        TlsClientProtocol protocol = new();
        TlsPeerStream stream = new(inner, protocol);
        try
        {
            protocol.Connect(client);
            await stream.HandshakeAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is TlsException or InvalidOperationException)
        {
            throw new IOException(DescribeHandshakeFailure(exception), exception);
        }
        stream.RemoteKeyprint = client.RemoteKeyprint;
        return stream;
    }

    /// <summary>
    /// Method that runs the TLS handshake with a hub, offering TLS 1.3 and TLS 1.2. It throws an IOException that names both keyprints
    /// when the certificate of the hub has another keyprint than expected.
    /// </summary>
    public static async Task<TlsPeerStream> ConnectHubAsync(Stream inner, String host, String? expectedKeyprint, CancellationToken cancellationToken)
    {
        HubTlsClient client = new(new BcTlsCrypto(new SecureRandom()), host, expectedKeyprint);
        TlsClientProtocol protocol = new();
        TlsPeerStream stream = new(inner, protocol);
        try
        {
            protocol.Connect(client);
            await stream.HandshakeAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is TlsException or InvalidOperationException or IOException)
        {
            if (client.IsKeyprintMismatch)
            {
                throw new IOException(LineConnection.DescribeKeyprintMismatch(expectedKeyprint, client.RemoteKeyprint), exception);
            }
            throw new IOException(DescribeHandshakeFailure(exception), exception);
        }
        stream.RemoteKeyprint = client.RemoteKeyprint;
        return stream;
    }

    /// <summary>
    /// Method that returns the text for a failed handshake. It names the side that ended it: an alert received from the other side
    /// means the other client refused something of this client, an alert raised here means this client refused something of the other.
    /// </summary>
    private static String DescribeHandshakeFailure(Exception exception)
    {
        // The method of the TLS library that refused the handshake tells which check failed; it goes to the log for diagnosis.
        String? origin = exception.StackTrace?.Split('\n').FirstOrDefault(line => line.Contains("Org.BouncyCastle", StringComparison.Ordinal))?.Trim();
        DcAvalonia.Core.Common.AppLog.Debug($"TLS handshake failure {exception.GetType().Name} {exception.Message} at {origin}; cause: {exception.InnerException?.Message}");
        if (exception is TlsFatalAlertReceived)
        {
            return $"The TLS handshake failed: the other side ended it with {exception.Message}";
        }
        return $"The TLS handshake failed: {exception.Message}";
    }

    /// <summary>
    /// Method that runs the TLS handshake as the side that accepted the connection.
    /// </summary>
    public static async Task<TlsPeerStream> AcceptAsync(Stream inner, TlsIdentity identity, CancellationToken cancellationToken)
    {
        PeerTlsServer server = new(new PeerTlsCrypto(), identity);
        TlsServerProtocol protocol = new();
        TlsPeerStream stream = new(inner, protocol);
        try
        {
            protocol.Accept(server);
            await stream.HandshakeAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is TlsException or InvalidOperationException)
        {
            throw new IOException(DescribeHandshakeFailure(exception), exception);
        }
        stream.RemoteKeyprint = server.RemoteKeyprint;
        return stream;
    }

    /// <summary>
    /// Method that returns decrypted bytes. It reads from the network until the library has data, and returns 0 when the connection closed.
    /// </summary>
    public override async ValueTask<Int32> ReadAsync(Memory<Byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.Length == 0)
        {
            return 0;
        }
        Byte[] network = ArrayPool<Byte>.Shared.Rent(32 * 1024);
        try
        {
            while (true)
            {
                Int32 copied = this.TakeInput(buffer);
                if (copied > 0)
                {
                    return copied;
                }
                bool isClosed = false;
                lock (this._sync)
                {
                    isClosed = this._protocol.IsClosed;
                }
                if (isClosed)
                {
                    return 0;
                }
                Int32 read = await this._inner.ReadAsync(network.AsMemory(), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return 0;
                }
                try
                {
                    lock (this._sync)
                    {
                        this._protocol.OfferInput(network, 0, read);
                    }
                }
                catch (TlsException exception)
                {
                    throw new IOException($"The TLS connection failed: {exception.Message}", exception);
                }

                // The library may answer received records, for example a close notice, with bytes of its own.
                await this.SendOutputAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<Byte>.Shared.Return(network);
        }
    }

    /// <summary>
    /// Method that encrypts and sends bytes.
    /// </summary>
    public override async ValueTask WriteAsync(ReadOnlyMemory<Byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.Length == 0)
        {
            return;
        }
        Byte[] plain = ArrayPool<Byte>.Shared.Rent(buffer.Length);
        try
        {
            buffer.CopyTo(plain);
            try
            {
                lock (this._sync)
                {
                    this._protocol.WriteApplicationData(plain, 0, buffer.Length);
                }
            }
            catch (TlsException exception)
            {
                throw new IOException($"The TLS connection failed: {exception.Message}", exception);
            }
        }
        finally
        {
            ArrayPool<Byte>.Shared.Return(plain);
        }
        await this.SendOutputAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Method that returns decrypted bytes into an array.
    /// </summary>
    public override Task<Int32> ReadAsync(Byte[] buffer, Int32 offset, Int32 count, CancellationToken cancellationToken)
    {
        return this.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    /// <summary>
    /// Method that encrypts and sends bytes from an array.
    /// </summary>
    public override Task WriteAsync(Byte[] buffer, Int32 offset, Int32 count, CancellationToken cancellationToken)
    {
        return this.WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    /// <summary>
    /// Method that reads decrypted bytes and waits for them. The connection code only uses the asynchronous calls.
    /// </summary>
    public override Int32 Read(Byte[] buffer, Int32 offset, Int32 count)
    {
        return this.ReadAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();
    }

    /// <summary>
    /// Method that encrypts and sends bytes and waits until they are sent. The connection code only uses the asynchronous calls.
    /// </summary>
    public override void Write(Byte[] buffer, Int32 offset, Int32 count)
    {
        this.WriteAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();
    }

    /// <summary>
    /// Method that sends buffered bytes of the network stream.
    /// </summary>
    public override void Flush()
    {
        this._inner.Flush();
    }

    /// <summary>
    /// Method that sends buffered bytes of the network stream.
    /// </summary>
    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        return this._inner.FlushAsync(cancellationToken);
    }

    /// <summary>
    /// Method that is not supported, since a connection has no position.
    /// </summary>
    public override Int64 Seek(Int64 offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    /// <summary>
    /// Method that is not supported, since a connection has no length.
    /// </summary>
    public override void SetLength(Int64 value)
    {
        throw new NotSupportedException();
    }

    /// <summary>
    /// Method that tells the other side that the connection ends, when that is still possible, and closes the network stream.
    /// </summary>
    public override async ValueTask DisposeAsync()
    {
        if (this._disposed)
        {
            return;
        }
        this._disposed = true;
        try
        {
            lock (this._sync)
            {
                this._protocol.Close();
            }
            using CancellationTokenSource limit = new(TimeSpan.FromSeconds(2));
            await this.SendOutputAsync(limit.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException or TlsException or InvalidOperationException)
        {
            // The other side may have closed the connection already. Then the close notice cannot be sent and is not needed.
        }
        await this._inner.DisposeAsync().ConfigureAwait(false);
        this._sendGate.Dispose();
        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Method that closes the network stream.
    /// </summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !this._disposed)
        {
            this._disposed = true;
            this._inner.Dispose();
            this._sendGate.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>
    /// Method that exchanges handshake messages until the library reports that the handshake is done.
    /// </summary>
    private async Task HandshakeAsync(CancellationToken cancellationToken)
    {
        Byte[] network = ArrayPool<Byte>.Shared.Rent(32 * 1024);
        try
        {
            while (true)
            {
                await this.SendOutputAsync(cancellationToken).ConfigureAwait(false);
                bool isHandshaking = false;
                lock (this._sync)
                {
                    isHandshaking = this._protocol.IsHandshaking;
                }
                if (!isHandshaking)
                {
                    return;
                }
                Int32 read = await this._inner.ReadAsync(network.AsMemory(), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new IOException("The connection closed during the TLS handshake.");
                }
                lock (this._sync)
                {
                    this._protocol.OfferInput(network, 0, read);
                }
            }
        }
        finally
        {
            ArrayPool<Byte>.Shared.Return(network);
        }
    }

    /// <summary>
    /// Method that copies decrypted bytes the library holds into the buffer. It returns 0 when the library has none.
    /// </summary>
    private Int32 TakeInput(Memory<Byte> buffer)
    {
        lock (this._sync)
        {
            Int32 available = this._protocol.GetAvailableInputBytes();
            if (available == 0)
            {
                return 0;
            }
            Int32 count = Math.Min(available, buffer.Length);
            Byte[] plain = ArrayPool<Byte>.Shared.Rent(count);
            try
            {
                this._protocol.ReadInput(plain, 0, count);
                plain.AsSpan(0, count).CopyTo(buffer.Span);
            }
            finally
            {
                ArrayPool<Byte>.Shared.Return(plain);
            }
            return count;
        }
    }

    /// <summary>
    /// Method that sends every encrypted byte the library has ready. One caller sends at a time, so the bytes keep their order.
    /// </summary>
    private async Task SendOutputAsync(CancellationToken cancellationToken)
    {
        await this._sendGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            while (true)
            {
                Byte[]? output = null;
                lock (this._sync)
                {
                    Int32 available = this._protocol.GetAvailableOutputBytes();
                    if (available > 0)
                    {
                        output = new Byte[available];
                        this._protocol.ReadOutput(output, 0, available);
                    }
                }
                if (output == null)
                {
                    break;
                }
                await this._inner.WriteAsync(output, cancellationToken).ConfigureAwait(false);
            }
            await this._inner.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            this._sendGate.Release();
        }
    }

    /// <summary>
    /// Keyprint of the certificate the other client presented, or null when it presented none.
    /// </summary>
    public String? RemoteKeyprint { get; private set; }

    /// <summary>
    /// True.
    /// </summary>
    public override bool CanRead => true;

    /// <summary>
    /// False.
    /// </summary>
    public override bool CanSeek => false;

    /// <summary>
    /// True.
    /// </summary>
    public override bool CanWrite => true;

    /// <summary>
    /// Not supported.
    /// </summary>
    public override Int64 Length => throw new NotSupportedException();

    /// <summary>
    /// Not supported.
    /// </summary>
    public override Int64 Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    private readonly Stream _inner;
    private readonly TlsProtocol _protocol;
    private readonly Lock _sync = new();
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private bool _disposed;
}
