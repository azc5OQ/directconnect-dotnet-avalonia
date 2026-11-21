using Org.BouncyCastle.Math;
using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto;

namespace DcAvalonia.Core.Net;

/// <summary>
/// Class that decides which Diffie-Hellman groups another client may use in the key exchange of TLS 1.0 to 1.2.
/// The library accepts only groups from its own list of standard groups of at least 2048 bits. Old Direct Connect clients built
/// with OpenSSL 0.9.8 or 1.0 use 1024-bit groups of their own. A group is accepted when its prime has between 1024 and 8192 bits
/// and is a safe prime, which means that (p - 1) / 2 is prime as well, and when the generator lies between 2 and p - 2.
/// A safe prime keeps the small-subgroup attack out, which is the reason for the check of the library.
/// </summary>
internal sealed class PeerDhGroupVerifier : TlsDHGroupVerifier
{
    /// <summary>
    /// Method that returns true when the group may be used.
    /// </summary>
    public bool Accept(DHGroup dhGroup)
    {
        BigInteger prime = dhGroup.P;
        BigInteger generator = dhGroup.G;
        Int32 bits = prime.BitLength;
        if (bits < TlsCipherSuites.SmallestPeerDhGroupBits || bits > 8192)
        {
            return false;
        }
        BigInteger two = BigInteger.Two;
        bool isGeneratorInRange = generator.CompareTo(two) >= 0 && generator.CompareTo(prime.Subtract(two)) <= 0;
        if (!isGeneratorInRange)
        {
            return false;
        }
        BigInteger half = prime.Subtract(BigInteger.One).ShiftRight(1);
        return prime.IsProbablePrime(40) && half.IsProbablePrime(40);
    }
}
