using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Infrastructure.Billing.Invoicing;

/// <summary>
/// Reads the active <c>PlatformFiscalIssuer</c> for an ARCA environment (design-974 §8.1).
/// The issuer table is platform config, not tenant-scoped, and the app role is SELECT-only;
/// a missing/corrupt row resolves to <c>null</c> so the worker fails closed instead of invoicing
/// with partial issuer data.
/// </summary>
public sealed class PlatformFiscalIssuerResolver : IPlatformFiscalIssuerResolver
{
    private readonly PosDbContext _db;
    private readonly ILogger<PlatformFiscalIssuerResolver> _logger;

    public PlatformFiscalIssuerResolver(PosDbContext db, ILogger<PlatformFiscalIssuerResolver> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<PlatformFiscalIssuerSnapshot?> GetActiveAsync(
        PlatformFiscalEnvironment environment,
        CancellationToken cancellationToken = default)
    {
        var environmentName = environment.ToString();
        var issuer = await _db.PlatformFiscalIssuers
            .AsNoTracking()
            .Where(i => i.IsActive && i.Environment == environmentName)
            .OrderByDescending(i => i.UpdatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (issuer is null)
            return null;

        if (!Enum.TryParse<PlatformIssuerIvaCondition>(issuer.IvaCondition, ignoreCase: true, out var ivaCondition)
            || !Enum.TryParse<PlatformIssuingMode>(issuer.IssuingMode, ignoreCase: true, out var issuingMode)
            || !Enum.TryParse<PlatformFiscalEnvironment>(issuer.Environment, ignoreCase: true, out var parsedEnvironment))
        {
            _logger.LogError(
                "Platform fiscal issuer {IssuerId} has an unparseable IvaCondition/IssuingMode/Environment; failing closed",
                issuer.Id);
            return null;
        }

        try
        {
            return PlatformFiscalIssuerSnapshot.Create(
                issuer.Id,
                issuer.Code,
                issuer.Cuit,
                issuer.LegalName,
                ivaCondition,
                issuer.DefaultInvoiceLetter,
                issuer.DefaultCbteTipo,
                issuer.DefaultCreditNoteCbteTipo,
                issuer.ManualPointOfSale,
                issuer.AutomatedRecePointOfSale,
                parsedEnvironment,
                issuingMode,
                issuer.KeyVaultCertName,
                issuer.KeyVaultCertVersion,
                issuer.IsActive);
        }
        catch (Exception ex) when (ex is ArgumentException or DomainValidationException)
        {
            _logger.LogError(ex, "Platform fiscal issuer {IssuerId} is invalid; failing closed", issuer.Id);
            return null;
        }
    }
}
