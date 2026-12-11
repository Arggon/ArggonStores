namespace ArggonStores.Infrastructure.Security;

public sealed class DataProtectionStoreOptions
{
    public const string SectionName = "DataProtection";

    public string? FileSystemPath { get; set; }

    public string? CertificatePath { get; set; }

    public string? CertificatePassword { get; set; }

    public string? PreviousCertificatePath { get; set; }

    public string? PreviousCertificatePassword { get; set; }

    public bool HasPersistentKeyRing =>
        !string.IsNullOrWhiteSpace(FileSystemPath);

    public bool HasCertificate =>
        !string.IsNullOrWhiteSpace(CertificatePath);
}
