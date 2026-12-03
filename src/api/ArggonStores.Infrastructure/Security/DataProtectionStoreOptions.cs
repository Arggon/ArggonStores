namespace ArggonStores.Infrastructure.Security;

public sealed class DataProtectionStoreOptions
{
    public const string SectionName = "DataProtection";

    public string? FileSystemPath { get; set; }

    public bool HasPersistentKeyRing =>
        !string.IsNullOrWhiteSpace(FileSystemPath);
}
