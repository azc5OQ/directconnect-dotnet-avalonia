using DcAvalonia.Core.Common;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.Tls.Crypto;
using Org.BouncyCastle.Tls.Crypto.Impl.BC;

namespace DcAvalonia.Core.Net;

/// <summary>
/// Class that is the BouncyCastle crypto implementation for connections with other clients. Old clients, for example StrongDC++ 2.21,
/// create certificates whose serial number is written as an INTEGER with no bytes (02 00), which the DER rules do not allow
/// and the library refuses to read. Such a certificate is repaired by writing the serial number as 0 (02 01 00) and read again.
/// A certificate that still cannot be read has its bytes written to the debug log.
/// </summary>
internal sealed class PeerTlsCrypto : BcTlsCrypto
{
    /// <summary>
    /// Constructor that uses a new random number generator.
    /// </summary>
    public PeerTlsCrypto() : base(new SecureRandom())
    {
    }

    /// <summary>
    /// Method that reads a certificate, and repairs it when it has the empty serial number of old clients.
    /// </summary>
    public override TlsCertificate CreateCertificate(Byte[] encoding)
    {
        return this.ReadCertificate(encoding, base.CreateCertificate);
    }

    /// <summary>
    /// Method that reads a certificate of the given type, which the TLS code calls, with the same repair.
    /// </summary>
    public override TlsCertificate CreateCertificate(Int16 type, Byte[] encoding)
    {
        return this.ReadCertificate(encoding, bytes => base.CreateCertificate(type, bytes));
    }

    /// <summary>
    /// Method that writes a serial number with no bytes (02 00) of a certificate as 0 (02 01 00) and corrects the lengths of the
    /// two sequences around it. It returns null when the certificate does not have this fault.
    /// </summary>
    internal static Byte[]? RepairEmptySerialNumber(Byte[] certificate)
    {
        bool isCertificate = TryReadHeader(certificate, 0, out Byte outerTag, out Int32 outerLength, out Int32 outerHeader) && outerTag == 0x30;
        if (!isCertificate)
        {
            return null;
        }
        Int32 tbsStart = outerHeader;
        bool isTbs = TryReadHeader(certificate, tbsStart, out Byte tbsTag, out Int32 tbsLength, out Int32 tbsHeader) && tbsTag == 0x30;
        if (!isTbs || tbsStart + tbsHeader + tbsLength > certificate.Length || outerHeader + outerLength > certificate.Length)
        {
            return null;
        }

        // The version field [0] comes first in version 2 and 3 certificates and is missing in version 1.
        Int32 position = tbsStart + tbsHeader;
        if (position < certificate.Length && certificate[position] == 0xA0)
        {
            bool hasVersion = TryReadHeader(certificate, position, out _, out Int32 versionLength, out Int32 versionHeader);
            if (!hasVersion)
            {
                return null;
            }
            position += versionHeader + versionLength;
        }
        bool isEmptySerial = position + 1 < certificate.Length && certificate[position] == 0x02 && certificate[position + 1] == 0x00;
        if (!isEmptySerial)
        {
            return null;
        }
        Int32 tbsEnd = tbsStart + tbsHeader + tbsLength;
        Byte[] tbsContent = [.. certificate[(tbsStart + tbsHeader)..position], 0x02, 0x01, 0x00, .. certificate[(position + 2)..tbsEnd]];
        Byte[] tbs = [.. EncodeHeader(0x30, tbsContent.Length), .. tbsContent];
        Byte[] outerContent = [.. tbs, .. certificate[tbsEnd..(outerHeader + outerLength)]];
        return [.. EncodeHeader(0x30, outerContent.Length), .. outerContent];
    }

    /// <summary>
    /// Method that reads a certificate with the given method of the library, and repairs and reads it again when it has the empty
    /// serial number of old clients. Any other failure is logged with the bytes of the certificate and passed on.
    /// </summary>
    private TlsCertificate ReadCertificate(Byte[] encoding, Func<Byte[], TlsCertificate> read)
    {
        try
        {
            return read(encoding);
        }
        catch (Exception exception)
        {
            Byte[]? repaired = RepairEmptySerialNumber(encoding);
            if (repaired != null)
            {
                AppLog.Info("The certificate of the other client has a serial number with no bytes, as old clients create it; it is read as serial number 0");
                return read(repaired);
            }
            AppLog.Debug($"A certificate of {encoding.Length} bytes could not be read ({exception.Message}): {Convert.ToHexString(encoding)}");
            throw;
        }
    }

    /// <summary>
    /// Method that reads the tag and the length of a DER element at the given position, in the short form (one byte) or the long form
    /// (0x81 to 0x84 followed by up to four length bytes). It returns false for any other form.
    /// </summary>
    private static bool TryReadHeader(Byte[] data, Int32 position, out Byte tag, out Int32 length, out Int32 headerLength)
    {
        tag = 0;
        length = 0;
        headerLength = 0;
        if (position + 2 > data.Length)
        {
            return false;
        }
        tag = data[position];
        Byte first = data[position + 1];
        if (first < 0x80)
        {
            length = first;
            headerLength = 2;
            return true;
        }
        Int32 count = first & 0x7F;
        if (count == 0 || count > 4 || position + 2 + count > data.Length)
        {
            return false;
        }
        for (Int32 index = 0; index < count; index++)
        {
            length = (length << 8) | data[position + 2 + index];
        }
        headerLength = 2 + count;
        return length >= 0;
    }

    /// <summary>
    /// Method that writes the tag and the length of a DER element, in the short form below 128 and in the long form above.
    /// </summary>
    private static Byte[] EncodeHeader(Byte tag, Int32 length)
    {
        if (length < 0x80)
        {
            return [tag, (Byte)length];
        }
        if (length <= 0xFF)
        {
            return [tag, 0x81, (Byte)length];
        }
        if (length <= 0xFFFF)
        {
            return [tag, 0x82, (Byte)(length >> 8), (Byte)length];
        }
        return [tag, 0x83, (Byte)(length >> 16), (Byte)(length >> 8), (Byte)length];
    }
}
