namespace ArggonStores.Domain.Abstractions;


public interface IStoreCredentialProtector
{
    Task<string> EncryptAsync(string plaintext, CancellationToken cancellationToken = default);
    Task<string> DecryptAsync(string encryptedValue, CancellationToken cancellationToken = default);
}
