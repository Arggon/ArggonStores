using ArggonStores.Domain.Abstractions;
using Microsoft.AspNetCore.DataProtection;

namespace ArggonStores.Infrastructure.Security;

/// <summary>
/// Encrypts and decrypts store credential secrets at rest using ASP.NET Core Data
/// Protection (AES-GCM). The Data Protection key ring is managed by the host
/// (configured via <c>AddDataProtection</c>) so secrets survive API restarts and
/// remain decryptable across replicas when a shared key repository is configured.
/// </summary>
public sealed class DataProtectionCredentialProtector : IStoreCredentialProtector
{
    private const string Purpose = "ArggonStores.StoreCredentialProtector.v1";

    private readonly IDataProtector _protector;

    public DataProtectionCredentialProtector(IDataProtectionProvider dataProtectionProvider)
    {
        _protector = dataProtectionProvider.CreateProtector(Purpose);
    }

    public Task<string> EncryptAsync(string plaintext, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plaintext);

        return Task.FromResult(_protector.Protect(plaintext));
    }

    public Task<string> DecryptAsync(string encryptedValue, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encryptedValue);

        return Task.FromResult(_protector.Unprotect(encryptedValue));
    }
}
