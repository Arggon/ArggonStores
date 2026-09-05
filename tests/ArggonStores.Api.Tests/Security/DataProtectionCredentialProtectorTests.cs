using System.Security.Cryptography;
using ArggonStores.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;

namespace ArggonStores.Tests.Security;

/// <summary>
/// Unit tests for <see cref="DataProtectionCredentialProtector"/> (spec
/// store-mercadopago-credentials — "Credentials are encrypted at rest"). The
/// protector is the single place where store credential secrets (AccessToken,
/// WebhookSecret, RefreshToken) are encrypted before persisting and decrypted in
/// memory for runtime use.
/// </summary>
public class DataProtectionCredentialProtectorTests
{
    private static DataProtectionCredentialProtector CreateProtector()
        => new(new EphemeralDataProtectionProvider());

    [Fact]
    public async Task EncryptThenDecrypt_RoundTripsToOriginalPlaintext()
    {
        var protector = CreateProtector();
        const string secret = "APP_USR-TEST_ACCESS_TOKEN_12345";

        var encrypted = await protector.EncryptAsync(secret);
        var decrypted = await protector.DecryptAsync(encrypted);

        Assert.Equal(secret, decrypted);
    }

    [Fact]
    public async Task Encrypt_ProducesCiphertextDifferentFromPlaintext()
    {
        var protector = CreateProtector();
        const string secret = "TEST_WEBHOOK_SECRET_VALUE_XYZ";

        var encrypted = await protector.EncryptAsync(secret);

        Assert.NotEqual(secret, encrypted);
        Assert.DoesNotContain(secret, encrypted, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Encrypt_SamePlaintextTwice_ProducesDifferentCiphertexts()
    {
        var protector = CreateProtector();
        const string secret = "TEST_ACCESS_TOKEN";

        var first = await protector.EncryptAsync(secret);
        var second = await protector.EncryptAsync(secret);

        // AES-GCM uses a fresh nonce per encryption, so identical plaintexts never
        // produce identical ciphertexts.
        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task Decrypt_TamperedCiphertext_Throws()
    {
        var protector = CreateProtector();

        var encrypted = await protector.EncryptAsync("APP_USR-TEST_ACCESS_TOKEN_12345");

        var tampered = Tamper(encrypted);

        await Assert.ThrowsAsync<CryptographicException>(() => protector.DecryptAsync(tampered));
    }

    [Fact]
    public async Task Decrypt_CiphertextFromAnotherProvider_Throws()
    {
        var firstProtector = CreateProtector();
        var secondProtector = CreateProtector();

        var encrypted = await firstProtector.EncryptAsync("APP_USR-TEST_ACCESS_TOKEN_12345");

        // The second protector's key ring is independent, so it cannot unprotect the
        // first one's ciphertext — exactly what an API restart with a lost key ring
        // would produce (design Risk 1: keys must be shared across replicas).
        await Assert.ThrowsAsync<CryptographicException>(() => secondProtector.DecryptAsync(encrypted));
    }

    [Fact]
    public async Task Decrypt_EmptyValue_Throws()
    {
        var protector = CreateProtector();

        await Assert.ThrowsAsync<ArgumentException>(() => protector.DecryptAsync(string.Empty));
    }

    [Fact]
    public async Task Encrypt_EmptyValue_Throws()
    {
        var protector = CreateProtector();

        await Assert.ThrowsAsync<ArgumentException>(() => protector.EncryptAsync(string.Empty));
    }

    /// <summary>Flips a character in the middle of the ciphertext to corrupt the MAC/AAD.</summary>
    private static string Tamper(string value)
    {
        var chars = value.ToCharArray();
        var middle = chars.Length / 2;
        chars[middle] = chars[middle] == 'A' ? 'B' : 'A';
        return new string(chars);
    }
}
