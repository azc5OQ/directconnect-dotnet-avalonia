using System.Security.Cryptography;
using DcAvalonia.Core.Common;
using Org.BouncyCastle.Asn1.Sec;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Asn1.X9;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Operators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.OpenSsl;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.X509;

namespace DcAvalonia.Core.Net;

/// <summary>
/// Class that holds the TLS certificate and private key of this client for encrypted connections with other clients.
/// The certificate is signed by its own key, as on every Direct Connect client. Other clients recognise it by its keyprint,
/// the SHA-256 hash of the certificate. Key and certificate are stored in one file in the data folder and are not put into a key store of the operating system.
/// </summary>
public sealed class TlsIdentity
{
    /// <summary>
    /// Name of the file in the data folder.
    /// </summary>
    public const String FileName = "client-certificate.pem";

    /// <summary>
    /// Constructor that stores the key and the certificate and computes the keyprint.
    /// </summary>
    private TlsIdentity(AsymmetricKeyParameter privateKey, X509Certificate certificate, String? dataDirectory)
    {
        this.PrivateKey = privateKey;
        this.CertificateBytes = certificate.GetEncoded();
        this.Keyprint = GetKeyprint(this.CertificateBytes);
        this._rsa = new Lazy<KeyAndCertificate>(() => LoadOrCreateRsa(dataDirectory));
    }

    /// <summary>
    /// Method that loads the identity from the data folder, or creates and stores a new one when the file is missing,
    /// cannot be read or holds a certificate that is no longer valid.
    /// </summary>
    public static TlsIdentity LoadOrCreate(String dataDirectory)
    {
        String path = Path.Combine(dataDirectory, FileName);
        KeyAndCertificate? stored = TryLoad(path);
        if (stored != null)
        {
            return new TlsIdentity(stored.PrivateKey, stored.Certificate, dataDirectory);
        }
        KeyAndCertificate generated = CreateEcdsa();
        TlsIdentity created = new(generated.PrivateKey, generated.Certificate, dataDirectory);
        try
        {
            Save(path, generated);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"The TLS certificate could not be stored in {path}, a new one is created at the next start: {exception.Message}");
        }
        return created;
    }

    /// <summary>
    /// Method that creates a new key pair on the curve P-256 and a certificate for it that is valid for ten years.
    /// </summary>
    public static TlsIdentity Create()
    {
        KeyAndCertificate generated = CreateEcdsa();
        return new TlsIdentity(generated.PrivateKey, generated.Certificate, null);
    }

    /// <summary>
    /// Method that creates an elliptic curve key on the curve P-256 and a self-signed certificate for it.
    /// </summary>
    private static KeyAndCertificate CreateEcdsa()
    {
        SecureRandom random = new();
        X9ECParameters curve = SecNamedCurves.GetByName("secp256r1");
        ECKeyPairGenerator generator = new();
        generator.Init(new ECKeyGenerationParameters(new ECNamedDomainParameters(SecObjectIdentifiers.SecP256r1, curve), random));
        AsymmetricCipherKeyPair pair = generator.GenerateKeyPair();
        // The name is given as a list of parts, since '+' separates parts in the text form of a certificate name.
        X509Name name = new([X509Name.CN], ["DC++ Avalonia"]);
        X509V3CertificateGenerator builder = new();
        builder.SetSerialNumber(new BigInteger(1, RandomNumberGenerator.GetBytes(16)));
        builder.SetIssuerDN(name);
        builder.SetSubjectDN(name);
        builder.SetNotBefore(DateTime.UtcNow.AddDays(-1));
        builder.SetNotAfter(DateTime.UtcNow.AddYears(10));
        builder.SetPublicKey(pair.Public);
        X509Certificate certificate = builder.Generate(new Asn1SignatureFactory("SHA256WITHECDSA", pair.Private, random));
        return new KeyAndCertificate(pair.Private, certificate);
    }

    /// <summary>
    /// Method that creates a 2048-bit RSA key and a self-signed certificate for it. Old clients, whose TLS library cannot use
    /// elliptic curve certificates, connect with it.
    /// </summary>
    private static KeyAndCertificate CreateRsa()
    {
        SecureRandom random = new();
        RsaKeyPairGenerator generator = new();
        generator.Init(new RsaKeyGenerationParameters(BigInteger.ValueOf(65537), random, 2048, 80));
        AsymmetricCipherKeyPair pair = generator.GenerateKeyPair();
        X509Name name = new([X509Name.CN], ["DC++ Avalonia"]);
        X509V3CertificateGenerator builder = new();
        builder.SetSerialNumber(new BigInteger(1, RandomNumberGenerator.GetBytes(16)));
        builder.SetIssuerDN(name);
        builder.SetSubjectDN(name);
        builder.SetNotBefore(DateTime.UtcNow.AddDays(-1));
        builder.SetNotAfter(DateTime.UtcNow.AddYears(10));
        builder.SetPublicKey(pair.Public);
        X509Certificate certificate = builder.Generate(new Asn1SignatureFactory("SHA256WITHRSA", pair.Private, random));
        return new KeyAndCertificate(pair.Private, certificate);
    }

    /// <summary>
    /// Method that reads the RSA certificate from the data folder, or creates and stores it. Without a data folder it is only kept in memory.
    /// </summary>
    private static KeyAndCertificate LoadOrCreateRsa(String? dataDirectory)
    {
        String? path = dataDirectory == null ? null : Path.Combine(dataDirectory, RsaFileName);
        KeyAndCertificate? stored = path == null ? null : TryLoad(path);
        if (stored != null)
        {
            return stored;
        }
        KeyAndCertificate created = CreateRsa();
        if (path == null)
        {
            return created;
        }
        try
        {
            Save(path, created);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"The RSA certificate could not be stored in {path}, a new one is created at the next start: {exception.Message}");
        }
        return created;
    }

    /// <summary>
    /// Method that computes the keyprint of a certificate in the "SHA256/base32" form used by ADC.
    /// </summary>
    public static String GetKeyprint(Byte[] certificateBytes)
    {
        return $"SHA256/{Base32.Encode(SHA256.HashData(certificateBytes))}";
    }

    /// <summary>
    /// Method that reads key and certificate from a PEM file. It returns null when the file is missing, damaged or holds an expired certificate.
    /// </summary>
    private static KeyAndCertificate? TryLoad(String path)
    {
        if (!File.Exists(path))
        {
            return null;
        }
        try
        {
            AsymmetricKeyParameter? privateKey = null;
            X509Certificate? certificate = null;
            using StreamReader text = new(path);
            PemReader reader = new(text);
            while (true)
            {
                Object? entry = reader.ReadObject();
                if (entry == null)
                {
                    break;
                }
                if (entry is AsymmetricCipherKeyPair pair)
                {
                    privateKey = pair.Private;
                }
                if (entry is AsymmetricKeyParameter { IsPrivate: true } key)
                {
                    privateKey = key;
                }
                if (entry is X509Certificate found)
                {
                    certificate = found;
                }
            }
            if (privateKey == null || certificate == null)
            {
                return null;
            }
            bool isValid = certificate.NotAfter > DateTime.UtcNow.AddDays(30);
            return isValid ? new KeyAndCertificate(privateKey, certificate) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidCastException or ArgumentException or FormatException or Org.BouncyCastle.Security.GeneralSecurityException)
        {
            AppLog.Warn($"The TLS certificate in {path} could not be read, a new one is created: {exception.Message}");
            return null;
        }
    }

    /// <summary>
    /// Method that writes key and certificate into one PEM file.
    /// </summary>
    private static void Save(String path, KeyAndCertificate value)
    {
        using StreamWriter text = new(path, false);
        PemWriter writer = new(text);
        writer.WriteObject(value.PrivateKey);
        writer.WriteObject(value.Certificate);
        writer.Writer.Flush();
    }

    /// <summary>
    /// Private key of the certificate.
    /// </summary>
    internal AsymmetricKeyParameter PrivateKey { get; }

    /// <summary>
    /// Certificate in its binary (DER) form.
    /// </summary>
    public Byte[] CertificateBytes { get; }

    /// <summary>
    /// Keyprint of the certificate, sent to ADC hubs so other clients can check that they reached this client.
    /// </summary>
    public String Keyprint { get; }

    /// <summary>
    /// Private key of the RSA certificate, created when it is first used.
    /// </summary>
    internal AsymmetricKeyParameter RsaPrivateKey => this._rsa.Value.PrivateKey;

    /// <summary>
    /// The RSA certificate in DER form. Only old clients without elliptic curve support get it. The keyprint announced on hubs
    /// stays the one of the elliptic curve certificate, since only clients that check keyprints use that one.
    /// </summary>
    public Byte[] RsaCertificateBytes => this._rsa.Value.Certificate.GetEncoded();

    /// <summary>
    /// File name of the RSA certificate and its key in the data folder.
    /// </summary>
    public const String RsaFileName = "client-certificate-rsa.pem";

    private readonly Lazy<KeyAndCertificate> _rsa;

    /// <summary>
    /// Class that holds a private key and the certificate for it.
    /// </summary>
    private sealed record KeyAndCertificate(AsymmetricKeyParameter PrivateKey, X509Certificate Certificate);
}
