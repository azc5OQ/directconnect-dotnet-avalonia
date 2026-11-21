using System.Net;
using System.Text;
using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto.Impl.BC;

namespace DcAvalonia.Core.Net;

/// <summary>
/// Class that describes this client to the BouncyCastle TLS library when it connects to a hub. It offers TLS 1.3 and TLS 1.2.
/// The TLS of the operating system is tried first; this class is used when the hub refuses it. That happens with hubs that accept
/// only TLS 1.3 on systems whose TLS has no version 1.3: Windows 10, macOS as .NET uses its TLS, and Android before version 10.
/// The certificate of the hub is accepted when no keyprint is expected, as with the TLS of the operating system, and must have
/// the expected keyprint otherwise. No own certificate is sent.
/// </summary>
internal sealed class HubTlsClient : DefaultTlsClient, TlsAuthentication
{
    /// <summary>
    /// Constructor that stores the host name for the server name extension and the keyprint the hub must have, or null.
    /// </summary>
    public HubTlsClient(BcTlsCrypto crypto, String host, String? expectedKeyprint) : base(crypto)
    {
        this._host = host;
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
    /// Method that stores the keyprint of the certificate the hub presented and refuses it when another keyprint is expected.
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
            this.IsKeyprintMismatch = true;
            throw new TlsFatalAlert(AlertDescription.bad_certificate);
        }
    }

    /// <summary>
    /// Method that answers a certificate request of the hub without a certificate. Hubs do not require one.
    /// </summary>
    public TlsCredentials? GetClientCredentials(CertificateRequest certificateRequest)
    {
        return null;
    }

    /// <summary>
    /// Method that offers TLS 1.3 and TLS 1.2.
    /// </summary>
    protected override ProtocolVersion[] GetSupportedVersions()
    {
        return ProtocolVersion.TLSv13.DownTo(ProtocolVersion.TLSv12);
    }

    /// <summary>
    /// Method that returns the cipher suites offered to the hub: the three TLS 1.3 suites and the common TLS 1.2 suites.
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
    /// Method that sends the host name of the hub in the server name extension, which hubs behind a shared address need.
    /// An IP address is not sent, as the TLS specification asks.
    /// </summary>
    protected override IList<ServerName>? GetSniServerNames()
    {
        bool isAddress = IPAddress.TryParse(this._host, out _);
        if (isAddress || this._host.Length == 0)
        {
            return null;
        }
        return [new ServerName(NameType.host_name, Encoding.ASCII.GetBytes(this._host))];
    }

    /// <summary>
    /// Keyprint of the certificate of the hub, set during the handshake.
    /// </summary>
    public String? RemoteKeyprint { get; private set; }

    /// <summary>
    /// Whether the handshake stopped because the certificate of the hub has another keyprint than expected.
    /// </summary>
    public bool IsKeyprintMismatch { get; private set; }

    private readonly String _host;
    private readonly String? _expectedKeyprint;
}
