namespace ArggonStores.Application.Billing.Invoicing;

/// <summary>
/// Active platform fiscal issuer for SaaS subscription fees (ADR-0012).
/// Configurable: monotributo Factura C now; SAS Factura A/B later. Never merchant credentials.
/// </summary>
public sealed record PlatformFiscalIssuerSnapshot(
    Guid Id,
    string Code,
    string Cuit,
    string LegalName,
    PlatformIssuerIvaCondition IvaCondition,
    string DefaultInvoiceLetter,
    int DefaultCbteTipo,
    int DefaultCreditNoteCbteTipo,
    int ManualPointOfSale,
    int AutomatedRecePointOfSale,
    PlatformFiscalEnvironment Environment,
    PlatformIssuingMode IssuingMode,
    string? KeyVaultCertName,
    string? KeyVaultCertVersion,
    bool IsActive)
{
    /// <summary>Punto de venta selected by the active <see cref="IssuingMode"/>.</summary>
    public int ActivePointOfSale =>
        IssuingMode == PlatformIssuingMode.AutomatedRece
            ? AutomatedRecePointOfSale
            : ManualPointOfSale;

    public static PlatformFiscalIssuerSnapshot Create(
        Guid id,
        string code,
        string cuit,
        string legalName,
        PlatformIssuerIvaCondition ivaCondition,
        string defaultInvoiceLetter,
        int defaultCbteTipo,
        int defaultCreditNoteCbteTipo,
        int manualPointOfSale,
        int automatedRecePointOfSale,
        PlatformFiscalEnvironment environment,
        PlatformIssuingMode issuingMode,
        string? keyVaultCertName,
        string? keyVaultCertVersion,
        bool isActive)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(legalName);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultInvoiceLetter);
        if (!ArggonStores.Domain.ValueObjects.Cuit.IsValid(cuit))
            throw new ArgumentException("Issuer CUIT must be 11 digits with a valid check digit.", nameof(cuit));
        if (manualPointOfSale <= 0)
            throw new ArgumentOutOfRangeException(nameof(manualPointOfSale));
        if (automatedRecePointOfSale <= 0)
            throw new ArgumentOutOfRangeException(nameof(automatedRecePointOfSale));
        if (manualPointOfSale == automatedRecePointOfSale)
            throw new ArgumentException("Manual and automated RECE puntos de venta must be distinct.");
        if (defaultCbteTipo <= 0)
            throw new ArgumentOutOfRangeException(nameof(defaultCbteTipo));
        if (defaultCreditNoteCbteTipo <= 0)
            throw new ArgumentOutOfRangeException(nameof(defaultCreditNoteCbteTipo));
        if (issuingMode == PlatformIssuingMode.AutomatedRece
            && (string.IsNullOrWhiteSpace(keyVaultCertName) || string.IsNullOrWhiteSpace(keyVaultCertVersion)))
        {
            throw new ArgumentException(
                "Automated RECE mode requires a pinned Key Vault certificate name and version.");
        }

        return new PlatformFiscalIssuerSnapshot(
            id,
            code.Trim(),
            ArggonStores.Domain.ValueObjects.Cuit.Normalize(cuit),
            legalName.Trim(),
            ivaCondition,
            defaultInvoiceLetter.Trim(),
            defaultCbteTipo,
            defaultCreditNoteCbteTipo,
            manualPointOfSale,
            automatedRecePointOfSale,
            environment,
            issuingMode,
            keyVaultCertName?.Trim(),
            keyVaultCertVersion?.Trim(),
            isActive);
    }
}
