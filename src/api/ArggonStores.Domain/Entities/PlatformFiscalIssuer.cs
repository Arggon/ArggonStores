using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// Global platform ARCA issuer for SaaS subscription Factura C / NC C (ADR-0012 / design-974 §8.1).
/// Not <see cref="Tenancy.ITenantScoped"/> — platform config; app role is SELECT-only.
/// </summary>
public sealed class PlatformFiscalIssuer
{
    private PlatformFiscalIssuer()
    {
    }

    public Guid Id { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Cuit { get; private set; } = string.Empty;
    public string LegalName { get; private set; } = string.Empty;
    /// <summary>Persist Application enum name: Monotributo / ResponsableInscripto.</summary>
    public string IvaCondition { get; private set; } = string.Empty;
    public string DefaultInvoiceLetter { get; private set; } = "C";
    public int DefaultCbteTipo { get; private set; }
    public int DefaultCreditNoteCbteTipo { get; private set; }
    public int ManualPointOfSale { get; private set; }
    public int AutomatedRecePointOfSale { get; private set; }
    /// <summary>Persist Application enum name: Homologacion / Production.</summary>
    public string Environment { get; private set; } = string.Empty;
    /// <summary>Persist Application enum name: ManualComprobantesEnLinea / AutomatedRece.</summary>
    public string IssuingMode { get; private set; } = string.Empty;
    public string? KeyVaultCertName { get; private set; }
    public string? KeyVaultCertVersion { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public static PlatformFiscalIssuer Create(
        string code,
        string cuit,
        string legalName,
        string ivaCondition,
        string defaultInvoiceLetter,
        int defaultCbteTipo,
        int defaultCreditNoteCbteTipo,
        int manualPointOfSale,
        int automatedRecePointOfSale,
        string environment,
        string issuingMode,
        DateTime utcNow,
        string? keyVaultCertName = null,
        string? keyVaultCertVersion = null,
        bool isActive = false,
        Guid? id = null)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new DomainValidationException("Code is required.");
        if (string.IsNullOrWhiteSpace(cuit))
            throw new DomainValidationException("Cuit is required.");
        if (string.IsNullOrWhiteSpace(legalName))
            throw new DomainValidationException("LegalName is required.");
        if (string.IsNullOrWhiteSpace(ivaCondition))
            throw new DomainValidationException("IvaCondition is required.");
        if (string.IsNullOrWhiteSpace(defaultInvoiceLetter))
            throw new DomainValidationException("DefaultInvoiceLetter is required.");
        if (string.IsNullOrWhiteSpace(environment))
            throw new DomainValidationException("Environment is required.");
        if (string.IsNullOrWhiteSpace(issuingMode))
            throw new DomainValidationException("IssuingMode is required.");
        if (defaultCbteTipo <= 0)
            throw new DomainValidationException("DefaultCbteTipo must be positive.");
        if (defaultCreditNoteCbteTipo <= 0)
            throw new DomainValidationException("DefaultCreditNoteCbteTipo must be positive.");
        if (manualPointOfSale <= 0)
            throw new DomainValidationException("ManualPointOfSale must be positive.");
        if (automatedRecePointOfSale <= 0)
            throw new DomainValidationException("AutomatedRecePointOfSale must be positive.");
        if (manualPointOfSale == automatedRecePointOfSale)
            throw new DomainValidationException("Manual and automated RECE puntos de venta must be distinct.");
        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return new PlatformFiscalIssuer
        {
            Id = id ?? Guid.NewGuid(),
            Code = code.Trim(),
            Cuit = cuit.Trim(),
            LegalName = legalName.Trim(),
            IvaCondition = ivaCondition.Trim(),
            DefaultInvoiceLetter = defaultInvoiceLetter.Trim(),
            DefaultCbteTipo = defaultCbteTipo,
            DefaultCreditNoteCbteTipo = defaultCreditNoteCbteTipo,
            ManualPointOfSale = manualPointOfSale,
            AutomatedRecePointOfSale = automatedRecePointOfSale,
            Environment = environment.Trim(),
            IssuingMode = issuingMode.Trim(),
            KeyVaultCertName = string.IsNullOrWhiteSpace(keyVaultCertName) ? null : keyVaultCertName.Trim(),
            KeyVaultCertVersion = string.IsNullOrWhiteSpace(keyVaultCertVersion) ? null : keyVaultCertVersion.Trim(),
            IsActive = isActive,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }
}
