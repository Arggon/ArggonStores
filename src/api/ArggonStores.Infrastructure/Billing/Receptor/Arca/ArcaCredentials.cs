using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Pkcs;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Billing.Receptor.Arca;

/// <summary>
/// Builds the WSAA <c>loginTicketRequest</c> (TRA). Times are server UTC (design-771 §2); the
/// 2-minute generation skew and 10-minute validity are the ARCA examples' shape and are
/// <b>[UNVERIFIED] against homologación</b> until the authorized smoke runs.
/// </summary>
public static class ArcaTraBuilder
{
    public const string TraVersion = "1.0";

    /// <summary>Backdates generationTime slightly so clock skew between us and ARCA cannot reject it.</summary>
    public static readonly TimeSpan GenerationSkew = TimeSpan.FromMinutes(2);

    /// <summary>TRA validity; ARCA only needs it to bridge the login call.</summary>
    public static readonly TimeSpan Validity = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Numeric uniqueId. The WSAA TRA schema defines it as an <b>unsigned 32-bit integer</b>
    /// (<c>xs:unsignedInt</c>), so it must stay within 0..4294967295 — a random 31-bit value keeps
    /// it schema-valid while <c>generationTime</c> provides the time dimension for uniqueness.
    /// Sending a larger number is rejected as <c>ns1:xml.bad</c> ("no se ha podido interpretar el
    /// XML contra el SCHEMA").
    /// </summary>
    public static string NewUniqueId(TimeProvider _) =>
        RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString(CultureInfo.InvariantCulture);

    /// <summary>Deterministic TRA XML for a given time/uniqueId (tests call this directly).</summary>
    public static string Build(DateTimeOffset now, string serviceName, string uniqueId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
        ArgumentException.ThrowIfNullOrWhiteSpace(uniqueId);
        var service = serviceName.Trim();

        var generation = (now.ToUniversalTime() - GenerationSkew).ToString(
            "yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
        var expiration = (now.ToUniversalTime() + Validity).ToString(
            "yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
        return string.Concat(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><loginTicketRequest version=\"",
            TraVersion,
            "\"><header><uniqueId>", Escape(uniqueId),
            "</uniqueId><generationTime>", generation,
            "</generationTime><expirationTime>", expiration,
            "</expirationTime></header><service>", Escape(service),
            "</service></loginTicketRequest>");
    }

    private static string Escape(string value) => System.Security.SecurityElement.Escape(value) ?? string.Empty;
}

/// <summary>
/// Loads and validates the X.509 certificate/private key for TRA signing. Certificate material is
/// configuration (Key Vault secret reference or mounted path), never committed and never logged;
/// messages only say what is wrong, not which secret or CUIT value was used.
/// <para>
/// <b>Holder binding is mandatory</b> (Security M1; ADR-0009 §5B.1 / design-771): the certificate
/// subject must expose a CUIT and it must equal the configured CUIT, re-checked on <b>every</b>
/// <see cref="GetCertificate"/> call. A different CUIT or an unparseable subject refuses the login —
/// there is no warning-and-proceed path.
/// </para>
/// </summary>
public sealed class ArcaCertificateProvider : IDisposable
{
    private readonly IOptionsMonitor<ArcaReceptorOptions> _options;
    private readonly ILogger<ArcaCertificateProvider> _logger;
    private readonly object _gate = new();
    private X509Certificate2? _certificate;

    public ArcaCertificateProvider(
        IOptionsMonitor<ArcaReceptorOptions> options,
        ILogger<ArcaCertificateProvider> logger)
    {
        _options = options;
        _logger = logger;
    }

    /// <summary>
    /// Loads (once) the configured certificate with a usable private key and enforces the
    /// cert-CUIT binding on every call, so a config/CUIT change can never reuse a mismatched cert.
    /// </summary>
    public X509Certificate2 GetCertificate()
    {
        lock (_gate)
        {
            _certificate ??= Load(_options.CurrentValue);
            EnsureCuitBinding(_certificate, _options.CurrentValue);
            return _certificate;
        }
    }

    /// <summary>
    /// Security M1 / ADR-0009 §5B.1 / design-771: configured CUIT must equal the certificate's
    /// subject CUIT before every login. Unparseable subject or mismatch ⇒ fail closed. Messages
    /// never echo either CUIT.
    /// </summary>
    private static void EnsureCuitBinding(X509Certificate2 certificate, ArcaReceptorOptions options)
    {
        var expected = ArcaReceptorOptions.NormalizeCuit(options.Cuit);
        if (expected.Length != 11)
        {
            throw new ArcaConfigurationException(
                "Billing:Receptor:Arca:Cuit must be configured with 11 digits before logging in to ARCA.");
        }

        var actual = ArcaCuit.TryExtract(certificate);
        if (actual is null)
        {
            throw new ArcaConfigurationException(
                "The ARCA certificate subject does not expose a CUIT; refusing to log in because the holder binding cannot be verified.");
        }

        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            throw new ArcaConfigurationException(
                "The ARCA certificate CUIT does not match the configured CUIT; refusing to log in.");
        }
    }

    private X509Certificate2 Load(ArcaReceptorOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Cuit))
            throw new ArcaConfigurationException("ARCA certificate requested without a configured CUIT.");

        X509Certificate2 certificate;
        if (!string.IsNullOrWhiteSpace(options.CertificatePkcs12Base64))
        {
            byte[] pkcs12;
            try
            {
                pkcs12 = Convert.FromBase64String(options.CertificatePkcs12Base64.Trim());
            }
            catch (FormatException ex)
            {
                throw new ArcaConfigurationException(
                    "Billing:Receptor:Arca:CertificatePkcs12Base64 is not valid base64.", ex);
            }

            try
            {
                certificate = LoadPkcs12(pkcs12, options.CertificatePassword);
            }
            catch (CryptographicException ex)
            {
                throw new ArcaConfigurationException(
                    "The configured ARCA certificate could not be loaded (wrong password or corrupt PKCS#12).",
                    ex);
            }
        }
        else
        {
            var certificatePath = options.CertificatePath?.Trim();
            if (string.IsNullOrWhiteSpace(certificatePath))
                throw new ArcaConfigurationException("No ARCA certificate source is configured.");

            if (!File.Exists(certificatePath))
                throw new ArcaConfigurationException("The configured ARCA certificate file was not found.");

            try
            {
                certificate = IsPemPath(certificatePath)
                    ? LoadPem(certificatePath, options.PrivateKeyPath?.Trim())
                    : LoadPkcs12(
                        File.ReadAllBytes(certificatePath),
                        options.CertificatePassword);
            }
            catch (CryptographicException ex)
            {
                throw new ArcaConfigurationException(
                    "The configured ARCA certificate could not be loaded (wrong password, corrupt PKCS#12 or an unmatched PEM key).",
                    ex);
            }
            catch (IOException ex)
            {
                throw new ArcaConfigurationException("The configured ARCA certificate file could not be read.", ex);
            }
        }

        if (!certificate.HasPrivateKey)
        {
            certificate.Dispose();
            throw new ArcaConfigurationException("The ARCA certificate has no usable private key.");
        }

        // The holder binding is enforced by EnsureCuitBinding on every GetCertificate() call.
        _logger.LogInformation(
            "ARCA certificate loaded; the holder CUIT binding is enforced before every login");
        return certificate;
    }

    private static X509Certificate2 LoadPkcs12(byte[] pkcs12, string? password) =>
        X509CertificateLoader.LoadPkcs12(
            pkcs12,
            string.IsNullOrEmpty(password) ? null : password,
            X509KeyStorageFlags.EphemeralKeySet);

    private static X509Certificate2 LoadPem(string certificatePath, string? privateKeyPath)
    {
        var keyPath = string.IsNullOrWhiteSpace(privateKeyPath) ? certificatePath : privateKeyPath;
        if (!File.Exists(keyPath))
            throw new ArcaConfigurationException("The configured ARCA private key file was not found.");

        using var pem = X509Certificate2.CreateFromPemFile(certificatePath, keyPath);
        // Re-import so the returned certificate owns an ephemeral key handle for the process lifetime.
        return X509CertificateLoader.LoadPkcs12(
            pem.Export(X509ContentType.Pkcs12),
            null,
            X509KeyStorageFlags.EphemeralKeySet);
    }

    private static bool IsPemPath(string path) =>
        path.EndsWith(".pem", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".crt", StringComparison.OrdinalIgnoreCase);

    public void Dispose()
    {
        lock (_gate)
        {
            _certificate?.Dispose();
            _certificate = null;
        }
    }
}

/// <summary>
/// Extracts the holder CUIT from a certificate subject. ARCA-issued certificates carry
/// <c>SERIALNUMBER=CUIT &lt;11 digits&gt;</c> (verified for the homologación certificate; the runbook
/// records the shape without the number). Returns null when no CUIT is present (never guesses a
/// number); the provider then refuses the login.
/// </summary>
internal static partial class ArcaCuit
{
    [GeneratedRegex(@"(?i)CUIT[^0-9]{0,4}(\d{11})", RegexOptions.CultureInvariant)]
    private static partial Regex CuitInSubject();

    public static string? TryExtract(X509Certificate2 certificate)
    {
        var match = CuitInSubject().Match(certificate.Subject);
        return match.Success ? match.Groups[1].Value : null;
    }
}

/// <summary>
/// Signs the TRA as CMS/PKCS#7 SignedData for WSAA (<c>loginCms</c>). Keeps Token/Sign out of
/// logs: the base64 signature is never logged, persisted or returned outside the login call.
/// </summary>
public sealed class ArcaCmsSigner
{
    public const string Sha256Oid = "2.16.840.1.101.3.4.2.1";
    public const string Sha1Oid = "1.3.14.3.2.26";

    private readonly ArcaCertificateProvider _certificates;

    public ArcaCmsSigner(ArcaCertificateProvider certificates) => _certificates = certificates;

    /// <summary>Base64 CMS over the UTF-8 TRA bytes, certificate included, digest from options.</summary>
    public string Sign(string traXml, string digest) =>
        SignCore(_certificates.GetCertificate(), traXml, digest);

    internal static string SignCore(X509Certificate2 certificate, string traXml, string digest)
    {
        var digestOid = ResolveDigestOid(digest);
        var content = new ContentInfo(Encoding.UTF8.GetBytes(traXml));
        var cms = new SignedCms(content, detached: false);
        var signer = new CmsSigner(certificate)
        {
            IncludeOption = X509IncludeOption.EndCertOnly,
            DigestAlgorithm = new Oid(digestOid),
        };
        cms.ComputeSignature(signer, silent: true);
        return Convert.ToBase64String(cms.Encode());
    }

    internal static string ResolveDigestOid(string? digest) =>
        digest?.Trim().ToUpperInvariant() switch
        {
            "SHA256" or "SHA-256" => Sha256Oid,
            "SHA1" or "SHA-1" => Sha1Oid,
            _ => throw new ArcaConfigurationException(
                "Billing:Receptor:Arca:TicketSigningDigest must be SHA256 or SHA1."),
        };
}
