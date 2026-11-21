using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto;
using Org.BouncyCastle.Tls.Crypto.Impl.BC;

namespace DcAvalonia.Core.Net;

/// <summary>
/// Class that describes this client to the TLS library when another client opens an encrypted connection to it.
/// It presents the own certificate and asks the other client for its certificate, without requiring one.
/// </summary>
internal sealed class PeerTlsServer : DefaultTlsServer
{
    /// <summary>
    /// Constructor that stores the own identity.
    /// </summary>
    public PeerTlsServer(BcTlsCrypto crypto, TlsIdentity identity) : base(crypto)
    {
        this._crypto = crypto;
        this._identity = identity;
    }

    /// <summary>
    /// Method that asks the other client for a certificate, so its keyprint can be compared with the one the hub announced.
    /// </summary>
    public override CertificateRequest GetCertificateRequest()
    {
        IList<SignatureAndHashAlgorithm> algorithms = TlsUtilities.GetDefaultSupportedSignatureAlgorithms(this.m_context);

        // TLS 1.3 has another form of the request: an empty request context instead of the list of certificate types.
        if (TlsUtilities.IsTlsV13(this.m_context))
        {
            return new CertificateRequest(TlsUtilities.EmptyBytes, algorithms, null, null);
        }
        // TLS 1.0 and 1.1 have no list of signature algorithms in the request.
        Int16[] types = [ClientCertificateType.rsa_sign, ClientCertificateType.ecdsa_sign];
        bool hasAlgorithmField = TlsUtilities.IsSignatureAlgorithmsExtensionAllowed(this.m_context.ServerVersion);
        return new CertificateRequest(types, hasAlgorithmField ? algorithms : null, null);
    }

    /// <summary>
    /// Method that returns the own certificate and its signer. In TLS 1.3 the key exchange no longer names the kind of certificate,
    /// so the ECDSA certificate is returned directly.
    /// </summary>
    public override TlsCredentials GetCredentials()
    {
        if (TlsUtilities.IsTlsV13(this.m_context))
        {
            return this.GetECDsaSignerCredentials();
        }
        return base.GetCredentials();
    }

    /// <summary>
    /// Method that stores the keyprint of the certificate the other client presented. A client without a certificate is accepted.
    /// </summary>
    public override void NotifyClientCertificate(Certificate clientCertificate)
    {
        if (clientCertificate == null || clientCertificate.IsEmpty)
        {
            return;
        }
        this.RemoteKeyprint = TlsIdentity.GetKeyprint(clientCertificate.GetCertificateAt(0).GetEncoded());
    }

    /// <summary>
    /// Method that returns the own certificate and a signer for it. The certificate holds an elliptic curve key.
    /// </summary>
    protected override TlsCredentialedSigner GetECDsaSignerCredentials()
    {
        // TLS 1.3 sends the certificate as a list of entries with an empty request context, TLS 1.2 sends the certificate alone.
        TlsCertificate certificate = this._crypto.CreateCertificate(this._identity.CertificateBytes);
        Certificate chain = TlsUtilities.IsTlsV13(this.m_context)
            ? new Certificate(TlsUtilities.EmptyBytes, [new CertificateEntry(certificate, null)])
            : new Certificate([certificate]);
        bool hasAlgorithmField = TlsUtilities.IsSignatureAlgorithmsExtensionAllowed(this.m_context.ServerVersion);
        SignatureAndHashAlgorithm? algorithm = hasAlgorithmField ? SignatureAndHashAlgorithm.GetInstance(HashAlgorithm.sha256, SignatureAlgorithm.ecdsa) : null;
        return new BcDefaultTlsCredentialedSigner(new TlsCryptoParameters(this.m_context), this._crypto, this._identity.PrivateKey, chain, algorithm);
    }

    /// <summary>
    /// Method that accepts TLS 1.3 down to TLS 1.0. Some clients offer only 1.3, and clients from before about 2012 only 1.0 or 1.1.
    /// </summary>
    protected override ProtocolVersion[] GetSupportedVersions()
    {
        return TlsCipherSuites.PeerVersions;
    }

    /// <summary>
    /// Method that tells the library to choose the suite in the order of this side. It uses the order of the other client by default,
    /// and then a client that lists RSA suites first would get the RSA certificate instead of the one whose keyprint the hub announced.
    /// </summary>
    protected override bool PreferLocalCipherSuites()
    {
        return true;
    }

    /// <summary>
    /// Method that returns the RSA certificate and its key for the key exchange in which the other client encrypts a secret
    /// with the RSA key (suites TLS_RSA_WITH_...), which the oldest clients use.
    /// </summary>
    protected override TlsCredentialedDecryptor GetRsaEncryptionCredentials()
    {
        Certificate chain = new([this._crypto.CreateCertificate(this._identity.RsaCertificateBytes)]);
        return new BcDefaultTlsCredentialedDecryptor(this._crypto, chain, this._identity.RsaPrivateKey);
    }

    /// <summary>
    /// Method that returns the RSA certificate and a signer for it, for the suites TLS_ECDHE_RSA_... and TLS_DHE_RSA_...
    /// TLS 1.0 and 1.1 name no signature algorithm, so null is passed there.
    /// </summary>
    protected override TlsCredentialedSigner GetRsaSignerCredentials()
    {
        Certificate chain = new([this._crypto.CreateCertificate(this._identity.RsaCertificateBytes)]);
        bool hasAlgorithmField = TlsUtilities.IsSignatureAlgorithmsExtensionAllowed(this.m_context.ServerVersion);
        SignatureAndHashAlgorithm? algorithm = hasAlgorithmField ? SignatureAndHashAlgorithm.GetInstance(HashAlgorithm.sha256, SignatureAlgorithm.rsa) : null;
        return new BcDefaultTlsCredentialedSigner(new TlsCryptoParameters(this.m_context), this._crypto, this._identity.RsaPrivateKey, chain, algorithm);
    }

    /// <summary>
    /// Method that offers only cipher suites that work with the elliptic curve key of the own certificate.
    /// </summary>
    protected override Int32[] GetSupportedCipherSuites()
    {
        return TlsCipherSuites.ForPeerServer(this.Crypto);
    }

    /// <summary>
    /// Keyprint of the certificate of the other client, or null when it presented none.
    /// </summary>
    public String? RemoteKeyprint { get; private set; }

    private readonly BcTlsCrypto _crypto;
    private readonly TlsIdentity _identity;
}
