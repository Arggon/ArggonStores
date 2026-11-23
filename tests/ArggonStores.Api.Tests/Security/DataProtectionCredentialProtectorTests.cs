using System.Security.Cryptography;
using ArggonStores.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;

namespace ArggonStores.Tests.Security;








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


    private static string Tamper(string value)
    {
        var chars = value.ToCharArray();
        var middle = chars.Length / 2;
        chars[middle] = chars[middle] == 'A' ? 'B' : 'A';
        return new string(chars);
    }
}
