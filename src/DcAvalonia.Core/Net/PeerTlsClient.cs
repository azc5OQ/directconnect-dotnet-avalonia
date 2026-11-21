using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto;
using Org.BouncyCastle.Tls.Crypto.Impl.BC;

namespace DcAvalonia.Core.Net;

/// <summary>
/// Class that describes this client to the TLS library when it opens an encrypted connection to another client.
/// It accepts the self-signed certificate of the other client, checks its keyprint when one is expected,
/// and presents the own certificate, which Direct Connect clients ask for.
/// </summary>
internal sealed class PeerTlsClient : DefaultTlsClient, TlsAuthentication
{
    /// <summary>
    /// Constructor that stores the own identity and the keyprint the other client must have. Null accepts any certificate.
    /// </summary>
    public PeerTlsClient(BcTlsCrypto crypto, TlsIdentity identity, String? expectedKeyprint) : base(crypto)
    {
        this._crypto = crypto;
        this._identity = identity;
        this._expectedKeyprint = expectedKeyprint;
    }

    /// <summary>
    /// Method that returns the object that handles the certificates, which is this object.
    /// </summary>
    public override TlsAuthentication GetAuthentication()
    {
        return this;
    }

    /// <summary>
    /// Method that stores the keyprint of the certificate the other client presented and refuses it when another keyprint is expected.
    /// </summary>
    public void NotifyServerCertificate(TlsServerCertificate serverCertificate)
    {
        Certificate chain = serverCertificate.Certificate;
        if (chain == null || chain.IsEmpty)
        {
            throw new TlsFatalAlert(AlertDescription.bad_certificate);
        }
        this.RemoteKeyprint = TlsIdentity.GetKeyprint(chain.GetCertificateAt(0).GetEncoded());
        bool isExpected = String.IsNullOrEmpty(this._expectedKeyprint) || String.Equals(this.RemoteKeyprint, this._expectedKeyprint, StringComparison.OrdinalIgnoreCase);
        if (!isExpected)
        {
            throw new TlsFatalAlert(AlertDescription.bad_certificate);
        }
    }

    /// <summary>
    /// Method that returns the own certificate and a signer for it when the other client asks for a certificate.
    /// </summary>
    public TlsCredentials? GetClientCredentials(CertificateRequest certificateRequest)
    {
        // TLS 1.3 sends the certificate together with the context of the request it answers, TLS 1.2 sends the certificate alone.
        if (TlsUtilities.IsTlsV13(this.m_context))
        {
            TlsCertificate certificate = this._crypto.CreateCertificate(this._identity.CertificateBytes);
            Certificate chain = new(certificateRequest.GetCertificateRequestContext(), [new CertificateEntry(certificate, null)]);
            return new BcDefaultTlsCredentialedSigner(new TlsCryptoParameters(this.m_context), this._crypto, this._identity.PrivateKey, chain, EcdsaAlgorithm);
        }

        // Before TLS 1.3 the request names the kinds of certificate the other client accepts. Old clients accept only RSA.
        Int16[] types = certificateRequest.CertificateTypes ?? [];
        if (types.Contains(ClientCertificateType.ecdsa_sign))
        {
            Certificate chain = new([this._crypto.CreateCertificate(this._identity.CertificateBytes)]);
            return new BcDefaultTlsCredentialedSigner(new TlsCryptoParameters(this.m_context), this._crypto, this._identity.PrivateKey, chain, this.GetAlgorithm(EcdsaAlgorithm));
        }
        if (types.Contains(ClientCertificateType.rsa_sign))
        {
            Certificate chain = new([this._crypto.CreateCertificate(this._identity.RsaCertificateBytes)]);
            return new BcDefaultTlsCredentialedSigner(new TlsCryptoParameters(this.m_context), this._crypto, this._identity.RsaPrivateKey, chain, this.GetAlgorithm(RsaAlgorithm));
        }
        return null;
    }

    /// <summary>
    /// Method that returns the signature algorithm to name in the handshake. TLS 1.0 and 1.1 have no field for it, so null is returned there.
    /// </summary>
    private SignatureAndHashAlgorithm? GetAlgorithm(SignatureAndHashAlgorithm algorithm)
    {
        bool hasAlgorithmField = TlsUtilities.IsSignatureAlgorithmsExtensionAllowed(this.m_context.ServerVersion);
        return hasAlgorithmField ? algorithm : null;
    }

    /// <summary>
    /// Method that returns the check for Diffie-Hellman groups, which also accepts the 1024-bit groups of old clients.
    /// </summary>
    public override TlsDHGroupVerifier GetDHGroupVerifier()
    {
        return new PeerDhGroupVerifier();
    }

    /// <summary>
    /// Method that offers TLS 1.3 down to TLS 1.0. Some clients accept only 1.3, and clients from before about 2012 know only 1.0 or 1.1.
    /// </summary>
    protected override ProtocolVersion[] GetSupportedVersions()
    {
        return TlsCipherSuites.PeerVersions;
    }

    /// <summary>
    /// Method that returns the offered cipher suites: the three TLS 1.3 suites and the common TLS 1.2 suites.
    /// </summary>
    protected override Int32[] GetSupportedCipherSuites()
    {
        return TlsCipherSuites.ForClient(this.Crypto);
    }

    /// <summary>
    /// Method that returns the key exchange groups for which the first TLS 1.3 message carries a key share.
    /// </summary>
    public override IList<Int32> GetEarlyKeyShareGroups()
    {
        return TlsCipherSuites.EarlyKeyShareGroups;
    }

    /// <summary>
    /// Keyprint of the certificate of the other client, set during the handshake.
    /// </summary>
    public String? RemoteKeyprint { get; private set; }

    private static readonly SignatureAndHashAlgorithm EcdsaAlgorithm = SignatureAndHashAlgorithm.GetInstance(HashAlgorithm.sha256, SignatureAlgorithm.ecdsa);
    private static readonly SignatureAndHashAlgorithm RsaAlgorithm = SignatureAndHashAlgorithm.GetInstance(HashAlgorithm.sha256, SignatureAlgorithm.rsa);
    private readonly BcTlsCrypto _crypto;
    private readonly TlsIdentity _identity;
    private readonly String? _expectedKeyprint;
}
