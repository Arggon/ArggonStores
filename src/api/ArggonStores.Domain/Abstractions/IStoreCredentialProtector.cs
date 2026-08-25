namespace ArggonStores.Domain.Abstractions;

/// <summary>Encrypts and decrypts store credential secrets at rest.</summary>
public interface IStoreCredentialProtector
{
    Task<string> EncryptAsync(string plaintext, CancellationToken cancellationToken = default);
    Task<string> DecryptAsync(string encryptedValue, CancellationToken cancellationToken = default);
}
