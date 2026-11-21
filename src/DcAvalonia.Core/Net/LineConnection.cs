using System.Buffers;
using System.IO.Compression;
using System.IO.Pipelines;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using DcAvalonia.Core.Common;
using ICSharpCode.SharpZipLib;
using ICSharpCode.SharpZipLib.Zip.Compression;

namespace DcAvalonia.Core.Net;

/// <summary>
/// Class that wraps a TCP connection, optionally over TLS, and reads separator-terminated lines or raw byte blocks.
/// </summary>
public sealed class LineConnection : IAsyncDisposable
{
    private const Int32 MaxLineLength = 4 * 1024 * 1024;

    /// <summary>
    /// First byte of a TLS connection: the record type "handshake".
    /// </summary>
    private const Byte TlsHandshakeByte = 22;

    /// <summary>
    /// Constructor that wraps an open socket and stream.
    /// </summary>
    private LineConnection(Socket socket, Stream stream, Byte separator)
    {
        this._socket = socket;
        this._stream = stream;
        this.Separator = separator;
        StreamPipeReaderOptions options = new(bufferSize: 64 * 1024, leaveOpen: true);
        this._reader = PipeReader.Create(stream, options);
    }

    /// <summary>
    /// Method that opens a TCP connection, starts TLS when asked, and checks the keyprint when one is given.
    /// TLS uses the operating system first: Schannel on Windows, OpenSSL on Linux, the TLS of Android and of macOS.
    /// When the hub refuses that handshake, the connection is opened again with the BouncyCastle TLS library, which offers TLS 1.3 and 1.2
    /// on every system. This is needed for hubs that accept only TLS 1.3 where the system has none: Windows 10, macOS as .NET uses its TLS,
    /// and Android before version 10.
    /// </summary>
    public static async Task<LineConnection> ConnectAsync(String host, Int32 port, bool useTls, String? keyprint, Byte separator, CancellationToken cancellationToken)
    {
        try
        {
            return await ConnectWithinTimeAsync(host, port, useTls, keyprint, separator, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The 20 second limit ended the attempt, not the caller. The text of the cancellation says nothing about that.
            throw new IOException($"{host}:{port} did not answer within 20 seconds.", exception);
        }
    }

    /// <summary>
    /// Method that runs ConnectAsync with a limit of 20 seconds for the connection and the TLS handshake together.
    /// </summary>
    private static async Task<LineConnection> ConnectWithinTimeAsync(String host, Int32 port, bool useTls, String? keyprint, Byte separator, CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        Socket socket = await OpenHubSocketAsync(host, port, timeout.Token).ConfigureAwait(false);
        String? presentedKeyprint = null;
        try
        {
            Stream stream = new NetworkStream(socket, true);
            if (!useTls)
            {
                return new LineConnection(socket, stream, separator);
            }
            SslStream sslStream = new(stream, false);
            SslClientAuthenticationOptions options = new()
            {
                TargetHost = host,
                RemoteCertificateValidationCallback = (sender, certificate, chain, errors) =>
                {
                    presentedKeyprint = certificate == null ? null : GetKeyprint(certificate);
                    return CheckKeyprint(certificate, keyprint);
                },
            };
            await sslStream.AuthenticateAsClientAsync(options, timeout.Token).ConfigureAwait(false);
            return new LineConnection(socket, sslStream, separator);
        }
        catch (AuthenticationException exception) when (presentedKeyprint != null && !CheckKeyprint(presentedKeyprint, keyprint))
        {
            socket.Dispose();
            throw new IOException(DescribeKeyprintMismatch(keyprint, presentedKeyprint), exception);
        }
        catch (AuthenticationException exception)
        {
            socket.Dispose();
            AppLog.Info($"The TLS of the operating system failed with {host}:{port} ({exception.Message}), connecting again with TLS 1.3 and 1.2 from BouncyCastle");
        }
        catch
        {
            socket.Dispose();
            throw;
        }
        Socket second = await OpenHubSocketAsync(host, port, timeout.Token).ConfigureAwait(false);
        try
        {
            NetworkStream stream = new(second, true);
            TlsPeerStream secure = await TlsPeerStream.ConnectHubAsync(stream, host, keyprint, timeout.Token).ConfigureAwait(false);
            return new LineConnection(second, secure, separator);
        }
        catch
        {
            second.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Method that opens the TCP connection to a hub.
    /// </summary>
    private static async Task<Socket> OpenHubSocketAsync(String host, Int32 port, CancellationToken cancellationToken)
    {
        Socket socket = new(SocketType.Stream, ProtocolType.Tcp)
        {
            NoDelay = true,
        };
        try
        {
            // NAT traversal opens peer connections from the local port of a hub connection, which the system only allows
            // when the first socket on that port was created with address reuse.
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            await socket.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Method that returns the text shown when the certificate of a hub has another keyprint than the address asks for.
    /// </summary>
    internal static String DescribeKeyprintMismatch(String? expected, String? presented)
    {
        return $"The certificate of the hub has the keyprint {presented}, but the address asks for {expected}. "
            + "The hub may have a new certificate, or another server answers at this address. "
            + "Without the part \"?kp=…\" the address connects without this check.";
    }

    /// <summary>
    /// Method that opens a TCP connection to another client and encrypts it with TLS, with the own certificate from the identity.
    /// keyprint is the keyprint the other client announced on the hub, or null when none is known.
    /// </summary>
    public static async Task<LineConnection> ConnectSecurePeerAsync(String host, Int32 port, TlsIdentity identity, String? keyprint, Byte separator, CancellationToken cancellationToken)
    {
        try
        {
            return await ConnectSecurePeerWithinTimeAsync(host, port, identity, keyprint, separator, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IOException($"{host}:{port} did not answer within 20 seconds.", exception);
        }
    }

    /// <summary>
    /// Method that runs ConnectSecurePeerAsync with a limit of 20 seconds for the connection and the TLS handshake together.
    /// </summary>
    private static async Task<LineConnection> ConnectSecurePeerWithinTimeAsync(String host, Int32 port, TlsIdentity identity, String? keyprint, Byte separator, CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        Socket socket = new(SocketType.Stream, ProtocolType.Tcp)
        {
            NoDelay = true,
        };
        try
        {
            await socket.ConnectAsync(host, port, timeout.Token).ConfigureAwait(false);
            NetworkStream stream = new(socket, true);
            TlsPeerStream secure = await TlsPeerStream.ConnectAsync(stream, identity, keyprint, timeout.Token).ConfigureAwait(false);
            return new LineConnection(socket, secure, separator)
            {
                IsSecure = true,
                RemoteKeyprint = secure.RemoteKeyprint,
            };
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Method that opens a connection to another client from a given local port, for NAT traversal. Both clients do this
    /// at the same time towards each other. The first attempts usually fail, because the router of the other side lets
    /// the connection in only after that side has sent its own attempt, so the attempt is repeated for some seconds.
    /// identity turns TLS on, and acceptHandshake tells which of the two TLS roles this side takes.
    /// </summary>
    public static async Task<LineConnection> ConnectFromLocalPortAsync(String host, Int32 port, Int32 localPort, TlsIdentity? identity, bool acceptHandshake, String? keyprint, Byte separator, CancellationToken cancellationToken)
    {
        DateTime deadline = DateTime.Now.AddSeconds(12);
        while (true)
        {
            Socket socket = new(SocketType.Stream, ProtocolType.Tcp)
            {
                NoDelay = true,
            };
            try
            {
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                // The socket handles both address families when the system has IPv6, and only IPv4 otherwise.
                IPAddress anyAddress = socket.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any;
                socket.Bind(new IPEndPoint(anyAddress, localPort));
                using CancellationTokenSource attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                attempt.CancelAfter(TimeSpan.FromSeconds(3));
                await socket.ConnectAsync(host, port, attempt.Token).ConfigureAwait(false);
                NetworkStream stream = new(socket, true);
                if (identity == null)
                {
                    return new LineConnection(socket, stream, separator);
                }
                using CancellationTokenSource handshake = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                handshake.CancelAfter(TimeSpan.FromSeconds(15));
                TlsPeerStream secure = acceptHandshake
                    ? await TlsPeerStream.AcceptAsync(stream, identity, handshake.Token).ConfigureAwait(false)
                    : await TlsPeerStream.ConnectAsync(stream, identity, keyprint, handshake.Token).ConfigureAwait(false);
                return new LineConnection(socket, secure, separator)
                {
                    IsSecure = true,
                    RemoteKeyprint = secure.RemoteKeyprint,
                };
            }
            catch (Exception exception) when (exception is SocketException or OperationCanceledException or IOException)
            {
                socket.Dispose();
                if (cancellationToken.IsCancellationRequested || DateTime.Now > deadline)
                {
                    throw new IOException($"No connection through the routers within 12 seconds: {exception.Message}", exception);
                }
            }
            await Task.Delay(250, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Method that wraps a socket accepted by the listener.
    /// </summary>
    public static LineConnection FromAcceptedSocket(Socket socket, Byte separator)
    {
        socket.NoDelay = true;
        NetworkStream stream = new(socket, true);
        return new LineConnection(socket, stream, separator);
    }

    /// <summary>
    /// Method that wraps a socket accepted by the listener and encrypts the connection when the other client starts a TLS handshake.
    /// The first byte tells the two cases apart: a TLS handshake starts with the byte 22, the Direct Connect protocols start with '$' or 'C'.
    /// The byte is looked at without taking it from the socket. Without an identity every connection is read as plain text.
    /// </summary>
    public static async Task<LineConnection> AcceptAsync(Socket socket, Byte separator, TlsIdentity? identity, CancellationToken cancellationToken)
    {
        socket.NoDelay = true;
        Byte[] first = new Byte[1];
        Int32 received = await socket.ReceiveAsync(first.AsMemory(), SocketFlags.Peek, cancellationToken).ConfigureAwait(false);
        NetworkStream stream = new(socket, true);
        bool isTls = received == 1 && first[0] == TlsHandshakeByte && identity != null;
        if (!isTls)
        {
            return new LineConnection(socket, stream, separator);
        }
        try
        {
            TlsPeerStream secure = await TlsPeerStream.AcceptAsync(stream, identity!, cancellationToken).ConfigureAwait(false);
            return new LineConnection(socket, secure, separator)
            {
                IsSecure = true,
                RemoteKeyprint = secure.RemoteKeyprint,
            };
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Method that computes the keyprint of a certificate in the "SHA256/base32" form used in adcs:// addresses.
    /// </summary>
    public static String GetKeyprint(X509Certificate certificate)
    {
        Byte[] hash = SHA256.HashData(certificate.GetRawCertData());
        return $"SHA256/{Base32.Encode(hash)}";
    }

    /// <summary>
    /// Method that reads the next line without the separator. It returns null when the remote side closed the connection.
    /// </summary>
    public async Task<Byte[]?> ReadLineAsync(CancellationToken cancellationToken)
    {
        if (this._inflater != null)
        {
            return await this.ReadCompressedLineAsync(cancellationToken).ConfigureAwait(false);
        }
        while (true)
        {
            ReadResult result = await this._reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            ReadOnlySequence<Byte> buffer = result.Buffer;
            SequencePosition? position = buffer.PositionOf(this.Separator);
            if (position != null)
            {
                Byte[] line = buffer.Slice(0, position.Value).ToArray();
                this._reader.AdvanceTo(buffer.GetPosition(1, position.Value));
                return line;
            }
            if (buffer.Length > MaxLineLength)
            {
                throw new InvalidDataException($"Line longer than {MaxLineLength} bytes.");
            }
            if (result.IsCompleted)
            {
                this._reader.AdvanceTo(buffer.End);
                return null;
            }
            this._reader.AdvanceTo(buffer.Start, buffer.End);
        }
    }

    /// <summary>
    /// Method that makes the bytes that follow be read as one zlib stream. ReadLineAsync then returns lines from the unpacked bytes
    /// until the zlib stream ends, and after that from the bytes as they arrive. Hubs send long groups of lines this way,
    /// for example the user list. It is called by the code that reads the lines, between two reads.
    /// </summary>
    public void StartCompressedInput()
    {
        if (this._packedChunk.Length == 0)
        {
            this._packedChunk = new Byte[16 * 1024];
            this._unpackedChunk = new Byte[64 * 1024];
        }
        this._inflater = new Inflater();
        this._unpacked.ResetWrittenCount();
        this._unpackedStart = 0;
    }

    /// <summary>
    /// Method that reads the next line with a time limit. It returns null when the connection closed.
    /// </summary>
    public async Task<Byte[]?> ReadLineAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        return await this.ReadLineAsync(limit.Token).ConfigureAwait(false);
    }

    /// <summary>
    /// Method that returns the first unread byte without consuming it, or -1 when the connection closed.
    /// </summary>
    public async Task<Int32> PeekByteAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            ReadResult result = await this._reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            ReadOnlySequence<Byte> buffer = result.Buffer;
            if (buffer.Length > 0)
            {
                Byte first = buffer.FirstSpan[0];
                this._reader.AdvanceTo(buffer.Start, buffer.Start);
                return first;
            }
            if (result.IsCompleted)
            {
                return -1;
            }
            this._reader.AdvanceTo(buffer.Start, buffer.End);
        }
    }

    /// <summary>
    /// Method that copies exactly count raw bytes from the connection to the destination stream.
    /// </summary>
    public async Task CopyBytesAsync(Stream destination, Int64 count, Action<Int64>? progress, CancellationToken cancellationToken)
    {
        Int64 remaining = count;
        while (remaining > 0)
        {
            ReadResult result = await this._reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            ReadOnlySequence<Byte> buffer = result.Buffer;
            if (buffer.Length == 0 && result.IsCompleted)
            {
                throw new EndOfStreamException($"Connection closed with {remaining} bytes left.");
            }
            Int64 take = Math.Min(remaining, buffer.Length);
            ReadOnlySequence<Byte> slice = buffer.Slice(0, take);
            foreach (ReadOnlyMemory<Byte> segment in slice)
            {
                await destination.WriteAsync(segment, cancellationToken).ConfigureAwait(false);
            }
            this._reader.AdvanceTo(slice.End);
            remaining -= take;
            progress?.Invoke(take);
        }
    }

    /// <summary>
    /// Method that reads one zlib stream from the connection and writes the unpacked bytes to the destination stream.
    /// The stream must unpack to exactly count bytes. The length of the packed data is not sent in advance,
    /// so the bytes are unpacked as they arrive and reading stops at the last byte of the zlib stream.
    /// The bytes after it, which belong to the next command, stay unread.
    /// </summary>
    public async Task CopyInflatedBytesAsync(Stream destination, Int64 count, Action<Int64>? progress, CancellationToken cancellationToken)
    {
        Inflater inflater = new();
        Byte[] input = ArrayPool<Byte>.Shared.Rent(64 * 1024);
        Byte[] output = ArrayPool<Byte>.Shared.Rent(64 * 1024);
        Int64 remaining = count;
        try
        {
            while (!inflater.IsFinished)
            {
                ReadResult result = await this._reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                ReadOnlySequence<Byte> buffer = result.Buffer;
                if (buffer.Length == 0 && result.IsCompleted)
                {
                    throw new EndOfStreamException($"Connection closed with {remaining} bytes left.");
                }
                Int32 offered = (Int32)Math.Min(input.Length, buffer.Length);
                buffer.Slice(0, offered).CopyTo(input);
                inflater.SetInput(input, 0, offered);
                while (true)
                {
                    Int32 produced = inflater.Inflate(output, 0, output.Length);
                    if (produced == 0)
                    {
                        break;
                    }
                    if (produced > remaining)
                    {
                        throw new InvalidDataException("The compressed data unpacks to more bytes than announced.");
                    }
                    await destination.WriteAsync(output.AsMemory(0, produced), cancellationToken).ConfigureAwait(false);
                    remaining -= produced;
                    progress?.Invoke(produced);
                }
                if (inflater.IsNeedingDictionary)
                {
                    throw new InvalidDataException("The compressed data needs a dictionary, which the protocol does not use.");
                }

                // Before the end of the zlib stream the unpacker has taken every offered byte, also the few it keeps for its next step.
                // At the end it reports the offered bytes it did not use. Those belong to the next command and stay unread.
                Int32 used = inflater.IsFinished ? offered - inflater.RemainingInput : offered;
                this._reader.AdvanceTo(buffer.GetPosition(used));
            }
            if (remaining != 0)
            {
                throw new InvalidDataException("The compressed data unpacks to fewer bytes than announced.");
            }
        }
        catch (SharpZipBaseException exception)
        {
            throw new InvalidDataException($"The compressed data is damaged: {exception.Message}", exception);
        }
        finally
        {
            ArrayPool<Byte>.Shared.Return(input);
            ArrayPool<Byte>.Shared.Return(output);
        }
    }

    /// <summary>
    /// Method that sends raw bytes. Writes from several tasks are serialized.
    /// </summary>
    public async Task SendAsync(ReadOnlyMemory<Byte> data, CancellationToken cancellationToken)
    {
        await this._writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await this._stream.WriteAsync(data, cancellationToken).ConfigureAwait(false);
            await this._stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            this._writeLock.Release();
        }
    }

    /// <summary>
    /// Method that encodes text and sends it. The text must already contain its separators.
    /// </summary>
    public Task SendTextAsync(String text, Encoding encoding, CancellationToken cancellationToken)
    {
        Byte[] data = encoding.GetBytes(text);
        return this.SendAsync(data, cancellationToken);
    }

    /// <summary>
    /// Method that sends count bytes from the source stream, used for uploads.
    /// </summary>
    public async Task SendStreamAsync(Stream source, Int64 count, Action<Int64>? progress, CancellationToken cancellationToken)
    {
        Byte[] buffer = ArrayPool<Byte>.Shared.Rent(64 * 1024);
        await this._writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Int64 remaining = count;
            while (remaining > 0)
            {
                Int32 wanted = (Int32)Math.Min(buffer.Length, remaining);
                Int32 read = await source.ReadAsync(buffer.AsMemory(0, wanted), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new EndOfStreamException($"Source ended with {remaining} bytes left.");
                }
                await this._stream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                remaining -= read;
                progress?.Invoke(read);
            }
            await this._stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            this._writeLock.Release();
            ArrayPool<Byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Method that sends count bytes from the source stream as one zlib stream, used for uploads the other client asked to compress.
    /// The progress counts the bytes before compression.
    /// </summary>
    public async Task SendCompressedStreamAsync(Stream source, Int64 count, Action<Int64>? progress, CancellationToken cancellationToken)
    {
        Byte[] buffer = ArrayPool<Byte>.Shared.Rent(64 * 1024);
        await this._writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Disposing the packer writes the end of the zlib stream. The connection stream stays open for the next command.
            await using (ZLibStream packer = new(this._stream, CompressionLevel.Fastest, true))
            {
                Int64 remaining = count;
                while (remaining > 0)
                {
                    Int32 wanted = (Int32)Math.Min(buffer.Length, remaining);
                    Int32 read = await source.ReadAsync(buffer.AsMemory(0, wanted), cancellationToken).ConfigureAwait(false);
                    if (read == 0)
                    {
                        throw new EndOfStreamException($"Source ended with {remaining} bytes left.");
                    }
                    await packer.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    remaining -= read;
                    progress?.Invoke(read);
                }
            }
            await this._stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            this._writeLock.Release();
            ArrayPool<Byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Method that closes the connection and releases the socket.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (this._disposed)
        {
            return;
        }
        this._disposed = true;
        try
        {
            await this._reader.CompleteAsync().ConfigureAwait(false);
            this._socket.Shutdown(SocketShutdown.Both);
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException or IOException)
        {
            // The remote side may have closed the socket already. There is nothing left to release in that case.
        }
        await this._stream.DisposeAsync().ConfigureAwait(false);
        this._socket.Dispose();
        this._writeLock.Dispose();
    }

    /// <summary>
    /// Method that reads the next line while the input is a zlib stream. When the stream has ended it continues with
    /// the bytes that follow it. It returns null when the remote side closed the connection.
    /// </summary>
    private async Task<Byte[]?> ReadCompressedLineAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            Byte[]? line = this.TakeUnpackedLine();
            if (line != null)
            {
                return line;
            }
            Inflater? inflater = this._inflater;
            if (inflater == null || inflater.IsFinished)
            {
                // The zlib stream ended. Unpacked bytes without a separator after them are returned as its last line.
                Byte[] rest = this._unpacked.WrittenSpan.Slice(this._unpackedStart).ToArray();
                this._inflater = null;
                this._unpacked.ResetWrittenCount();
                this._unpackedStart = 0;
                if (rest.Length > 0)
                {
                    return rest;
                }
                return await this.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            }
            bool status = await this.UnpackNextBytesAsync(inflater, cancellationToken).ConfigureAwait(false);
            if (!status)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Method that returns the next complete line from the unpacked bytes, or null when they hold no separator.
    /// </summary>
    private Byte[]? TakeUnpackedLine()
    {
        ReadOnlySpan<Byte> unread = this._unpacked.WrittenSpan.Slice(this._unpackedStart);
        Int32 index = unread.IndexOf(this.Separator);
        Int32 length = index >= 0 ? index : unread.Length;
        if (length > MaxLineLength)
        {
            throw new InvalidDataException($"Line longer than {MaxLineLength} bytes.");
        }
        if (index < 0)
        {
            return null;
        }
        Byte[] line = unread.Slice(0, index).ToArray();
        this._unpackedStart += index + 1;
        return line;
    }

    /// <summary>
    /// Method that takes up to 16 KiB of the zlib stream from the connection and adds what they unpack to. At the end of
    /// the zlib stream the bytes after it stay unread. It returns false when the remote side closed the connection.
    /// </summary>
    private async Task<bool> UnpackNextBytesAsync(Inflater inflater, CancellationToken cancellationToken)
    {
        ReadResult result = await this._reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        ReadOnlySequence<Byte> buffer = result.Buffer;
        if (buffer.Length == 0)
        {
            this._reader.AdvanceTo(buffer.End);
            return !result.IsCompleted;
        }

        // The lines already returned are removed, so the buffer holds one unfinished line at most before the new bytes are added.
        Byte[] unfinished = this._unpacked.WrittenSpan.Slice(this._unpackedStart).ToArray();
        this._unpacked.ResetWrittenCount();
        this._unpacked.Write(unfinished.AsSpan());
        this._unpackedStart = 0;
        Int32 offered = (Int32)Math.Min(this._packedChunk.Length, buffer.Length);
        buffer.Slice(0, offered).CopyTo(this._packedChunk);
        try
        {
            inflater.SetInput(this._packedChunk, 0, offered);
            while (true)
            {
                Int32 produced = inflater.Inflate(this._unpackedChunk, 0, this._unpackedChunk.Length);
                if (produced == 0)
                {
                    break;
                }
                this._unpacked.Write(this._unpackedChunk.AsSpan(0, produced));
            }
        }
        catch (SharpZipBaseException exception)
        {
            throw new InvalidDataException($"The compressed data from the hub is damaged: {exception.Message}", exception);
        }
        if (inflater.IsNeedingDictionary)
        {
            throw new InvalidDataException("The compressed data needs a dictionary, which the protocol does not use.");
        }

        // Before the end of the zlib stream the unpacker has taken every offered byte. At the end it reports the bytes it did not use.
        Int32 used = inflater.IsFinished ? offered - inflater.RemainingInput : offered;
        this._reader.AdvanceTo(buffer.GetPosition(used));
        return true;
    }

    /// <summary>
    /// Method that accepts a TLS certificate. Hubs use self-signed certificates, so only a given keyprint is checked.
    /// </summary>
    private static bool CheckKeyprint(X509Certificate? certificate, String? keyprint)
    {
        bool status = String.IsNullOrEmpty(keyprint);
        if (status)
        {
            return true;
        }
        if (certificate == null)
        {
            return false;
        }
        String actual = GetKeyprint(certificate);
        bool matches = CheckKeyprint(actual, keyprint);
        if (!matches)
        {
            AppLog.Warn($"Keyprint mismatch, expected {keyprint}, got {actual}");
        }
        return matches;
    }

    /// <summary>
    /// Method that compares a keyprint with the expected one. No expected keyprint accepts every keyprint.
    /// </summary>
    private static bool CheckKeyprint(String actual, String? keyprint)
    {
        return String.IsNullOrEmpty(keyprint) || String.Equals(actual, keyprint, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Byte that ends a line: '|' for NMDC and '\n' for ADC.
    /// </summary>
    public Byte Separator { get; set; }

    /// <summary>
    /// Whether the connection with another client is encrypted with TLS.
    /// </summary>
    public bool IsSecure { get; private init; }

    /// <summary>
    /// Keyprint of the certificate the other client presented on an encrypted connection, or null when it presented none.
    /// </summary>
    public String? RemoteKeyprint { get; private init; }

    /// <summary>
    /// Address of the remote side.
    /// </summary>
    public IPEndPoint? RemoteEndPoint => this._socket.RemoteEndPoint as IPEndPoint;

    /// <summary>
    /// Local address of the connection.
    /// </summary>
    public IPEndPoint? LocalEndPoint => this._socket.LocalEndPoint as IPEndPoint;

    private readonly Socket _socket;
    private readonly Stream _stream;
    private readonly PipeReader _reader;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private bool _disposed;
    private readonly ArrayBufferWriter<Byte> _unpacked = new();
    private Inflater? _inflater;
    private Int32 _unpackedStart;
    private Byte[] _packedChunk = [];
    private Byte[] _unpackedChunk = [];
}
