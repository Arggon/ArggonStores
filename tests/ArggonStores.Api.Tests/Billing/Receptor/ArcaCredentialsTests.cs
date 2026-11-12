using System.Globalization;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;
using ArggonStores.Infrastructure.Billing.Receptor.Arca;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.Billing.Receptor;

/// <summary>
/// #1266 minimal slice: TRA construction and CMS/PKCS#7 signing for WSAA, on a self-signed
/// throwaway certificate. Hermetic — no ARCA endpoint or Key Vault is touched.
/// </summary>
public class ArcaCredentialsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 15, 0, 0, TimeSpan.Zero);

    private static ArcaCertificateProvider NewCertificateProvider(ArcaReceptorOptions? options = null)
    {
        var monitor = new TestOptionsMonitor<ArcaReceptorOptions>(options ?? ArcaTestOptions.Valid());
        return new ArcaCertificateProvider(monitor, NullLogger<ArcaCertificateProvider>.Instance);
    }

    [Fact]
    public void Tra_HasWsaShape_TimesAndService()
    {
        var tra = ArcaTraBuilder.Build(Now, "wsfe", "1234567890");
        var document = XDocument.Parse(tra);

        Assert.Equal("loginTicketRequest", document.Root!.Name.LocalName);
        Assert.Equal("1.0", document.Root.Attribute("version")!.Value);

        var header = document.Root.Element("header")!;
        Assert.Equal("1234567890", header.Element("uniqueId")!.Value);
        Assert.Equal(
            Now.Add(-ArcaTraBuilder.GenerationSkew).ToUniversalTime(),
            DateTimeOffset.Parse(header.Element("generationTime")!.Value, CultureInfo.InvariantCulture));
        Assert.Equal(
            Now.Add(ArcaTraBuilder.Validity).ToUniversalTime(),
            DateTimeOffset.Parse(header.Element("expirationTime")!.Value, CultureInfo.InvariantCulture));
        Assert.Equal("wsfe", document.Root.Element("service")!.Value);
    }

    [Fact]
    public void Tra_TrimsServiceName()
    {
        var tra = ArcaTraBuilder.Build(Now, "  wsfe  ", "7");

        Assert.Equal("wsfe", XDocument.Parse(tra).Root!.Element("service")!.Value);
    }

    [Fact]
    public void Tra_EscapesServiceName_AndKeepsOneDeclaration()
    {
        var tra = ArcaTraBuilder.Build(Now, "ws<fe>&\"'", "unique<id>");

        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?>", tra, StringComparison.Ordinal);
        var document = XDocument.Parse(tra);
        Assert.Equal("ws<fe>&\"'", document.Root!.Element("service")!.Value);
        Assert.Equal("unique<id>", document.Root.Element("header")!.Element("uniqueId")!.Value);
    }

    [Fact]
    public void NewUniqueId_IsNumericAndFitsUnsigned32Bit()
    {
        // WSAA TRA schema: uniqueId is xs:unsignedInt. A larger value is rejected as ns1:xml.bad.
        var time = new FakeTimeProvider(Now);
        for (var i = 0; i < 32; i++)
        {
            var uniqueId = ArcaTraBuilder.NewUniqueId(time);
            Assert.All(uniqueId, character => Assert.True(char.IsAsciiDigit(character)));
            Assert.True(uint.TryParse(uniqueId, System.Globalization.CultureInfo.InvariantCulture, out _));
        }
    }

    [Fact]
    public void Sign_Sha256_ProducesVerifiableCmsOverTheTra()
    {
        using var provider = NewCertificateProvider();
        var signer = new ArcaCmsSigner(provider);
        var tra = ArcaTraBuilder.Build(Now, "wsfe", "4242");

        var base64 = signer.Sign(tra, "SHA256");

        var cms = new SignedCms();
        cms.Decode(Convert.FromBase64String(base64));
        cms.CheckSignature(verifySignatureOnly: true);

        Assert.Equal(tra, Encoding.UTF8.GetString(cms.ContentInfo.Content));
        var signerInfo = Assert.Single(cms.SignerInfos.Cast<SignerInfo>());
        Assert.Equal(ArcaCmsSigner.Sha256Oid, signerInfo.DigestAlgorithm?.Value);
        Assert.NotNull(signerInfo.Certificate);
    }

    [Fact]
    public void Sign_Sha1_UsesSha1Digest()
    {
        using var provider = NewCertificateProvider();
        var signer = new ArcaCmsSigner(provider);

        var base64 = signer.Sign(ArcaTraBuilder.Build(Now, "wsfe", "4242"), "SHA1");

        var cms = new SignedCms();
        cms.Decode(Convert.FromBase64String(base64));
        cms.CheckSignature(verifySignatureOnly: true);
        Assert.Equal(ArcaCmsSigner.Sha1Oid, Assert.Single(cms.SignerInfos.Cast<SignerInfo>()).DigestAlgorithm?.Value);
    }

    [Theory]
    [InlineData("MD5")]
    [InlineData("")]
    [InlineData("SHA384")]
    public void ResolveDigestOid_RejectsUnsupportedDigest(string digest)
    {
        using var certificate = ArcaTestCertificate.Create();
        Assert.Throws<ArcaConfigurationException>(() => ArcaCmsSigner.SignCore(certificate, "<x/>", digest));
    }

    [Fact]
    public void CertificateProvider_LoadsInlinePkcs12_AndExtractsCuit()
    {
        using var provider = NewCertificateProvider();
        using var certificate = provider.GetCertificate();

        Assert.True(certificate.HasPrivateKey);
        Assert.Equal(ArcaTestCertificate.Cuit, ArcaCuit.TryExtract(certificate));
    }

    [Fact]
    public void CertificateProvider_RejectsCuitMismatch_FailClosed()
    {
        var options = ArcaTestOptions.Valid(o => o.Cuit = ArcaTestCertificate.OtherCuit);
        using var provider = NewCertificateProvider(options);

        var error = Assert.Throws<ArcaConfigurationException>(() => provider.GetCertificate());
        Assert.DoesNotContain(ArcaTestCertificate.OtherCuit, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ArcaTestCertificate.Cuit, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CertificateProvider_LoadsPemCertificateAndKeyPair()
    {
        var directory = Path.Combine(Path.GetTempPath(), "arggon-arca-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var certificatePath = Path.Combine(directory, "cert.pem");
        var keyPath = Path.Combine(directory, "key.pem");
        try
        {
            using var generated = ArcaTestCertificate.Create();
            File.WriteAllText(certificatePath, generated.ExportCertificatePem());
            using var rsa = generated.GetRSAPrivateKey()!;
            File.WriteAllText(keyPath, rsa.ExportPkcs8PrivateKeyPem());

            var options = ArcaTestOptions.Valid(o =>
            {
                o.CertificatePkcs12Base64 = null;
                o.CertificatePassword = null;
                o.CertificatePath = certificatePath;
                o.PrivateKeyPath = keyPath;
            });
            using var provider = NewCertificateProvider(options);
            using var certificate = provider.GetCertificate();

            Assert.True(certificate.HasPrivateKey);
            Assert.Equal(generated.Thumbprint, certificate.Thumbprint);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void CertificateProvider_MissingFile_FailsClosed()
    {
        var options = ArcaTestOptions.Valid(o =>
        {
            o.CertificatePkcs12Base64 = null;
            o.CertificatePath = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.p12");
        });
        using var provider = NewCertificateProvider(options);

        Assert.Throws<ArcaConfigurationException>(() => provider.GetCertificate());
    }

    [Fact]
    public void CertificateProvider_RejectsUnparseableSubject_FailClosed()
    {
        var options = ArcaTestOptions.Valid(o =>
        {
            o.CertificatePkcs12Base64 = Convert.ToBase64String(ArcaTestCertificate.CreatePkcs12(cuit: null));
            o.CertificatePassword = ArcaTestCertificate.Password;
        });
        using var provider = NewCertificateProvider(options);

        var error = Assert.Throws<ArcaConfigurationException>(() => provider.GetCertificate());
        Assert.Contains("does not expose a CUIT", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CertificateProvider_EnforcesBindingBeforeEveryCall()
    {
        var options = ArcaTestOptions.Valid();
        var monitor = new TestOptionsMonitor<ArcaReceptorOptions>(options);
        using var provider = new ArcaCertificateProvider(monitor, NullLogger<ArcaCertificateProvider>.Instance);

        using var certificate = provider.GetCertificate(); // matching CUIT: allowed
        Assert.True(certificate.HasPrivateKey);

        // Config reload / rotation changes the expected holder: the next login must refuse.
        monitor.CurrentValue.Cuit = ArcaTestCertificate.OtherCuit;
        Assert.Throws<ArcaConfigurationException>(() => provider.GetCertificate());
    }

    [Fact]
    public void CertificateProvider_InvalidBase64_FailsClosed()
    {
        var options = ArcaTestOptions.Valid(o => o.CertificatePkcs12Base64 = "not-base64!");
        using var provider = NewCertificateProvider(options);

        Assert.Throws<ArcaConfigurationException>(() => provider.GetCertificate());
    }

    [Fact]
    public void CertificateProvider_NoCertificateSource_FailsClosed()
    {
        var options = ArcaTestOptions.Valid(o =>
        {
            o.CertificatePkcs12Base64 = null;
            o.CertificatePath = null;
        });
        using var provider = NewCertificateProvider(options);

        Assert.Throws<ArcaConfigurationException>(() => provider.GetCertificate());
    }
}
