namespace ArggonStores.Infrastructure.Security;

public sealed class DataProtectionStoreOptions
{
    public const string SectionName = "DataProtection";

    public AzureBlobStorageOptions? AzureBlobStorage { get; set; }

    public string? FileSystemPath { get; set; }

    public AzureKeyVaultOptions? AzureKeyVault { get; set; }

    public bool HasPersistentKeyRing =>
        !string.IsNullOrWhiteSpace(AzureBlobStorage?.Uri) || !string.IsNullOrWhiteSpace(FileSystemPath);
}

public sealed class AzureBlobStorageOptions
{
    public string? Uri { get; set; }
}

public sealed class AzureKeyVaultOptions
{
    public string? KeyIdentifier { get; set; }
}
