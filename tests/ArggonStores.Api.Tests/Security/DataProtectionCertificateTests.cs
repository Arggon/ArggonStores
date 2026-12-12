using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ArggonStores.Infrastructure.Extensions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArggonStores.Tests.Security;

public class DataProtectionCertificateTests
{
    [Fact]
    public void AddSecurityServices_WithACertificate_WritesEncryptedKeys_AndDecryptsPayloads()
    {
        var root = NewTempDirectory();
        try
        {
            var keyRingPath = Path.Combine(root, "keys");
            var certificate = WritePkcs12(Path.Combine(root, "certificates"), "certificate.pfx");
            var configuration = Configuration(keyRingPath, certificate, null);

            using (var provider = BuildProvider(configuration))
            {
                var protector = provider.GetRequiredService<IDataProtectionProvider>().CreateProtector("arggonstores-tests");
                var protectedPayload = protector.Protect("mercadopago-credentials");

                var keyFile = Assert.Single(Directory.EnumerateFiles(keyRingPath, "key-*.xml"));
                var keyXml = File.ReadAllText(keyFile);
                Assert.Contains("<encryptedSecret", keyXml);
                Assert.DoesNotContain("<masterKey", keyXml);

                using (var otherProvider = BuildProvider(configuration))
                {
                    var otherProtector = otherProvider.GetRequiredService<IDataProtectionProvider>()
                        .CreateProtector("arggonstores-tests");
                    Assert.Equal("mercadopago-credentials", otherProtector.Unprotect(protectedPayload));
                }
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void AddSecurityServices_WithoutACertificate_WritesTheMasterKeyInTheClear()
    {
        var root = NewTempDirectory();
        try
        {
            var keyRingPath = Path.Combine(root, "keys");
            var configuration = Configuration(keyRingPath, null, null);

            using (var provider = BuildProvider(configuration))
            {
                var protector = provider.GetRequiredService<IDataProtectionProvider>().CreateProtector("arggonstores-tests");
                var protectedPayload = protector.Protect("mercadopago-credentials");

                var keyFile = Assert.Single(Directory.EnumerateFiles(keyRingPath, "key-*.xml"));
                var keyXml = File.ReadAllText(keyFile);
                Assert.Contains("<masterKey", keyXml);

                using (var otherProvider = BuildProvider(configuration))
                {
                    var otherProtector = otherProvider.GetRequiredService<IDataProtectionProvider>()
                        .CreateProtector("arggonstores-tests");
                    Assert.Equal("mercadopago-credentials", otherProtector.Unprotect(protectedPayload));
                }
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void AddSecurityServices_DuringARotation_DecryptsPayloadsOfThePreviousCertificate()
    {
        var root = NewTempDirectory();
        try
        {
            var keyRingPath = Path.Combine(root, "keys");
            var previous = WritePkcs12(Path.Combine(root, "previous"), "certificate.pfx");
            var previousConfiguration = Configuration(keyRingPath, previous, null);

            string protectedPayload;
            using (var oldProvider = BuildProvider(previousConfiguration))
            {
                var oldProtector = oldProvider.GetRequiredService<IDataProtectionProvider>().CreateProtector("arggonstores-tests");
                protectedPayload = oldProtector.Protect("mercadopago-credentials");
            }

            var current = WritePkcs12(Path.Combine(root, "current"), "certificate.pfx");
            var rotatedConfiguration = Configuration(keyRingPath, current, previous);

            string newProtectedPayload;
            using (var rotatedProvider = BuildProvider(rotatedConfiguration))
            {
                var rotatedProtector = rotatedProvider.GetRequiredService<IDataProtectionProvider>()
                    .CreateProtector("arggonstores-tests");
                Assert.Equal("mercadopago-credentials", rotatedProtector.Unprotect(protectedPayload));
                newProtectedPayload = rotatedProtector.Protect("new-credential");
            }

            using (var freshProvider = BuildProvider(rotatedConfiguration))
            {
                var freshProtector = freshProvider.GetRequiredService<IDataProtectionProvider>()
                    .CreateProtector("arggonstores-tests");
                Assert.Equal("new-credential", freshProtector.Unprotect(newProtectedPayload));
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static ServiceProvider BuildProvider(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(new DataProtectionStoreValidatorTests.StubHostEnvironment("Testing"));
        services.AddSecurityServices(configuration);
        return services.BuildServiceProvider();
    }

    private static IConfigurationRoot Configuration(string keyRingPath, (string Path, string Password)? certificate, (string Path, string Password)? previousCertificate)
    {
        var settings = new Dictionary<string, string?>
        {
            ["DataProtection:FileSystemPath"] = keyRingPath,
        };
        if (certificate != null)
        {
            settings["DataProtection:CertificatePath"] = certificate.Value.Path;
            settings["DataProtection:CertificatePassword"] = certificate.Value.Password;
        }
        if (previousCertificate != null)
        {
            settings["DataProtection:PreviousCertificatePath"] = previousCertificate.Value.Path;
            settings["DataProtection:PreviousCertificatePassword"] = previousCertificate.Value.Password;
        }
        return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    }

    internal static (string Path, string Password) WritePkcs12(string directory, string fileName)
    {
        Directory.CreateDirectory(directory);
        var password = "password-" + Guid.NewGuid().ToString("N");
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=arggonstores-dataprotection-test",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        var path = Path.Combine(directory, fileName);
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pkcs12, password));
        return (path, password);
    }

    private static string NewTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "arggonstores-dataprotection-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}
