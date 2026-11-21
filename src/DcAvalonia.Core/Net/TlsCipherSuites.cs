using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto;

namespace DcAvalonia.Core.Net;

/// <summary>
/// Class that holds the cipher suites and key exchange groups this client offers with the BouncyCastle TLS library,
/// for hub connections and for connections with other clients. The default lists of the library have no TLS_AES_256_GCM_SHA384,
/// and some hubs and clients accept only that TLS 1.3 suite.
/// </summary>
internal static class TlsCipherSuites
{
    /// <summary>
    /// Method that returns the suites for the side that opens the connection: the three TLS 1.3 suites and the common TLS 1.2 suites
    /// with ECDSA and RSA certificates, limited to those the crypto implementation supports.
    /// </summary>
    public static Int32[] ForClient(TlsCrypto crypto)
    {
        Int32[] suites =
        [
            .. Tls13,
            CipherSuite.TLS_ECDHE_ECDSA_WITH_AES_256_GCM_SHA384,
            CipherSuite.TLS_ECDHE_ECDSA_WITH_AES_128_GCM_SHA256,
            CipherSuite.TLS_ECDHE_ECDSA_WITH_CHACHA20_POLY1305_SHA256,
            CipherSuite.TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384,
            CipherSuite.TLS_ECDHE_RSA_WITH_AES_128_GCM_SHA256,
            CipherSuite.TLS_ECDHE_RSA_WITH_CHACHA20_POLY1305_SHA256,
            CipherSuite.TLS_ECDHE_ECDSA_WITH_AES_128_CBC_SHA256,
            CipherSuite.TLS_ECDHE_RSA_WITH_AES_128_CBC_SHA256,
            CipherSuite.TLS_ECDHE_ECDSA_WITH_AES_256_CBC_SHA,
            CipherSuite.TLS_ECDHE_RSA_WITH_AES_256_CBC_SHA,
            CipherSuite.TLS_ECDHE_ECDSA_WITH_AES_128_CBC_SHA,
            CipherSuite.TLS_ECDHE_RSA_WITH_AES_128_CBC_SHA,
            CipherSuite.TLS_DHE_RSA_WITH_AES_256_GCM_SHA384,
            CipherSuite.TLS_DHE_RSA_WITH_AES_128_GCM_SHA256,
            CipherSuite.TLS_DHE_RSA_WITH_AES_256_CBC_SHA,
            CipherSuite.TLS_DHE_RSA_WITH_AES_128_CBC_SHA,
            CipherSuite.TLS_RSA_WITH_AES_256_GCM_SHA384,
            CipherSuite.TLS_RSA_WITH_AES_128_GCM_SHA256,
            CipherSuite.TLS_RSA_WITH_AES_256_CBC_SHA,
            CipherSuite.TLS_RSA_WITH_AES_128_CBC_SHA,
        ];
        return TlsUtilities.GetSupportedCipherSuites(crypto, suites);
    }

    /// <summary>
    /// Method that returns the suites for the side that accepts a connection from another client, in the order of preference.
    /// The suites for the elliptic curve certificate come first, so every client that can use it gets the certificate whose keyprint
    /// the hub announced. The RSA suites at the end serve old clients that cannot use elliptic curve certificates.
    /// </summary>
    public static Int32[] ForPeerServer(TlsCrypto crypto)
    {
        Int32[] suites =
        [
            .. Tls13,
            CipherSuite.TLS_ECDHE_ECDSA_WITH_AES_128_GCM_SHA256,
            CipherSuite.TLS_ECDHE_ECDSA_WITH_AES_256_GCM_SHA384,
            CipherSuite.TLS_ECDHE_ECDSA_WITH_CHACHA20_POLY1305_SHA256,
            CipherSuite.TLS_ECDHE_ECDSA_WITH_AES_128_CBC_SHA256,
            CipherSuite.TLS_ECDHE_ECDSA_WITH_AES_128_CBC_SHA,
            CipherSuite.TLS_ECDHE_ECDSA_WITH_AES_256_CBC_SHA,
            CipherSuite.TLS_ECDHE_RSA_WITH_AES_128_GCM_SHA256,
            CipherSuite.TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384,
            CipherSuite.TLS_ECDHE_RSA_WITH_AES_128_CBC_SHA,
            CipherSuite.TLS_ECDHE_RSA_WITH_AES_256_CBC_SHA,
            CipherSuite.TLS_DHE_RSA_WITH_AES_128_CBC_SHA,
            CipherSuite.TLS_DHE_RSA_WITH_AES_256_CBC_SHA,
            CipherSuite.TLS_RSA_WITH_AES_128_CBC_SHA,
            CipherSuite.TLS_RSA_WITH_AES_256_CBC_SHA,
        ];
        return TlsUtilities.GetSupportedCipherSuites(crypto, suites);
    }

    /// <summary>
    /// Versions offered on connections with other clients: TLS 1.3 down to TLS 1.0. Clients from before about 2012 know only
    /// TLS 1.0 or 1.1, for example StrongDC++ 2.21. Both sides pick the newest version they share, so newer clients still use 1.3 or 1.2.
    /// </summary>
    public static ProtocolVersion[] PeerVersions => ProtocolVersion.TLSv13.DownTo(ProtocolVersion.TLSv10);

    /// <summary>
    /// Smallest size in bits of a Diffie-Hellman group accepted from another client. Old OpenSSL versions use 1024-bit groups,
    /// which the library refuses by default (it asks for 2048).
    /// </summary>
    public const Int32 SmallestPeerDhGroupBits = 1024;

    /// <summary>
    /// Key exchange groups for which the first TLS 1.3 message carries a key share: X25519 and P-256.
    /// A side that accepts only P-256 then needs no second round of the handshake.
    /// </summary>
    public static IList<Int32> EarlyKeyShareGroups => [NamedGroup.x25519, NamedGroup.secp256r1];

    private static readonly Int32[] Tls13 =
    [
        CipherSuite.TLS_AES_256_GCM_SHA384,
        CipherSuite.TLS_AES_128_GCM_SHA256,
        CipherSuite.TLS_CHACHA20_POLY1305_SHA256,
    ];
}
