using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using DcAvalonia.Core.Common;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Parameters;

namespace DcAvalonia.Core.Dht;

/// <summary>
/// Class that packs and unpacks DHT packets as StrongDC++ does. A packet holds one ADC line of type U, "U&lt;command&gt; &lt;client ID&gt; …\n".
/// The line is compressed with zlib when that makes it smaller; the packet then starts with the byte 0xC1. When the client ID of the
/// receiver is known, the packet is encrypted with RC4: a random first byte, then the encrypted bytes of 0x5B followed by the packet.
/// The RC4 key is the Tiger hash of the UDP key the receiver gave this client (field UK) followed by the client ID of the receiver,
/// or of the client ID alone when no UDP key is known. A UDP key is the Tiger tree root of the DHT key of a client followed by the
/// IP address of the other side as text, so each client has a different key for each address.
/// </summary>
public static class DhtPacketCodec
{
    /// <summary>
    /// Method that builds a packet from an ADC line, which ends with a line feed. targetCid null sends it unencrypted.
    /// </summary>
    public static Byte[] Encode(String line, Byte[]? targetCid, Byte[]? udpKey)
    {
        Byte[] packet = Compress(Encoding.UTF8.GetBytes(line));
        return targetCid == null ? packet : Encrypt(packet, targetCid, udpKey);
    }

    /// <summary>
    /// Method that reads a packet and returns its ADC line, or null when it cannot be decrypted, decompressed or is not an ADC line
    /// of type U. An encrypted packet is first decrypted with the UDP key this client gave the sender, then with the client ID alone.
    /// usedUdpKey tells whether the first key fitted.
    /// </summary>
    public static String? Decode(Byte[] packet, Byte[] ownCid, Byte[]? ownKeyForSender, out bool usedUdpKey)
    {
        usedUdpKey = false;
        if (packet.Length < 2)
        {
            return null;
        }
        Byte[] data = packet;
        bool isEncrypted = data[0] != PlainHeader && data[0] != CompressedHeader;
        if (isEncrypted)
        {
            Byte[]? decrypted = ownKeyForSender == null ? null : Decrypt(data, Combine(ownKeyForSender, ownCid));
            usedUdpKey = decrypted != null;
            decrypted ??= Decrypt(data, ownCid);
            if (decrypted == null)
            {
                return null;
            }
            data = decrypted;
        }
        if (data.Length > 0 && data[0] == CompressedHeader)
        {
            Byte[]? inflated = Decompress(data.AsSpan(1));
            if (inflated == null)
            {
                return null;
            }
            data = inflated;
        }
        bool isLine = data.Length > 1 && data[0] == PlainHeader && data[^1] == (Byte)'\n';
        return isLine ? Encoding.UTF8.GetString(data) : null;
    }

    /// <summary>
    /// Method that returns the UDP key a client with the given DHT key uses for the given address: the Tiger tree root of the key
    /// followed by the address as text. Data shorter than one leaf (1024 bytes) has the hash of its single leaf as root.
    /// </summary>
    public static Byte[] ComputeUdpKey(Byte[] dhtKey, String ipText)
    {
        Byte[] address = Encoding.ASCII.GetBytes(ipText);
        Byte[] leaf = new Byte[1 + dhtKey.Length + address.Length];
        dhtKey.CopyTo(leaf, 1);
        address.CopyTo(leaf, 1 + dhtKey.Length);
        return TigerHash.Compute(leaf);
    }

    /// <summary>
    /// Method that compresses a line with zlib at the strongest level and puts 0xC1 in front, or returns the line as it is
    /// when the compressed form is not smaller.
    /// </summary>
    internal static Byte[] Compress(Byte[] plain)
    {
        using MemoryStream output = new();
        using (ZLibStream zlib = new(output, CompressionLevel.SmallestSize, true))
        {
            zlib.Write(plain);
        }
        if (output.Length > plain.Length)
        {
            return plain;
        }
        Byte[] packed = new Byte[output.Length + 1];
        packed[0] = CompressedHeader;
        output.ToArray().CopyTo(packed, 1);
        return packed;
    }

    /// <summary>
    /// Method that decompresses zlib data, or returns null when the data is not valid or larger than MaxPacketSize.
    /// </summary>
    private static Byte[]? Decompress(ReadOnlySpan<Byte> data)
    {
        try
        {
            using MemoryStream input = new(data.ToArray());
            using ZLibStream zlib = new(input, CompressionMode.Decompress);
            using MemoryStream output = new();
            Byte[] buffer = new Byte[8192];
            while (true)
            {
                Int32 read = zlib.Read(buffer, 0, buffer.Length);
                if (read == 0)
                {
                    break;
                }
                output.Write(buffer, 0, read);
                if (output.Length > MaxPacketSize)
                {
                    return null;
                }
            }
            return output.ToArray();
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    /// Method that encrypts a packet for a receiver: a random first byte that is neither 'U' nor 0xC1, then RC4 over 0x5B and the packet.
    /// </summary>
    private static Byte[] Encrypt(Byte[] packet, Byte[] targetCid, Byte[]? udpKey)
    {
        Byte[] key = udpKey == null ? TigerHash.Compute(targetCid) : TigerHash.Compute(Combine(udpKey, targetCid));
        Byte[] plain = new Byte[packet.Length + 1];
        plain[0] = EncryptionMagic;
        packet.CopyTo(plain, 1);
        Byte[] result = new Byte[packet.Length + 2];
        Byte first = (Byte)RandomNumberGenerator.GetInt32(256);
        result[0] = first == PlainHeader || first == CompressedHeader ? (Byte)(first + 1) : first;
        RC4Engine engine = new();
        engine.Init(true, new KeyParameter(key));
        engine.ProcessBytes(plain, 0, plain.Length, result, 1);
        return result;
    }

    /// <summary>
    /// Method that decrypts a packet with the Tiger hash of the given bytes as RC4 key. It returns the packet without the first byte
    /// and without 0x5B, or null when the decrypted data does not start with 0x5B, which means the key did not fit.
    /// </summary>
    private static Byte[]? Decrypt(Byte[] packet, Byte[] keySource)
    {
        Byte[] key = TigerHash.Compute(keySource);
        Byte[] plain = new Byte[packet.Length - 1];
        RC4Engine engine = new();
        engine.Init(false, new KeyParameter(key));
        engine.ProcessBytes(packet, 1, packet.Length - 1, plain, 0);
        return plain.Length > 0 && plain[0] == EncryptionMagic ? plain.AsSpan(1).ToArray() : null;
    }

    /// <summary>
    /// Method that joins two byte arrays.
    /// </summary>
    private static Byte[] Combine(Byte[] first, Byte[] second)
    {
        Byte[] joined = new Byte[first.Length + second.Length];
        first.CopyTo(joined, 0);
        second.CopyTo(joined, first.Length);
        return joined;
    }

    /// <summary>
    /// First byte of an unencrypted, uncompressed packet: the type letter of an ADC UDP line.
    /// </summary>
    public const Byte PlainHeader = (Byte)'U';

    /// <summary>
    /// First byte of a compressed packet.
    /// </summary>
    public const Byte CompressedHeader = 0xC1;

    /// <summary>
    /// First decrypted byte of an encrypted packet, which shows that the key fitted.
    /// </summary>
    public const Byte EncryptionMagic = 0x5B;

    /// <summary>
    /// Largest packet after decompression that is accepted.
    /// </summary>
    public const Int32 MaxPacketSize = 64 * 1024;
}
