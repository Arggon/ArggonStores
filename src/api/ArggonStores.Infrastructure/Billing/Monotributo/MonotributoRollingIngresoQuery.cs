using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Billing.Monotributo;

/// <summary>
/// Platform-scope sum of authorized Factura C − NC C by <c>CbteFch</c> (Finance #974).
/// Production environment + monotributo issuer CUIT (active or not); CbteTipo 11/13 required (null excluded).
/// Issuer CUIT is compared as digits only:
/// <c>regexp_replace("Cuit", '[^0-9]', '', 'g')</c> equals the normalized config CUIT.
/// Empty, malformed, or unmatched CUIT fail-closes with <c>IssuerFound = false</c>
/// (no all-issuer sum, no silent zero).
/// Caller must <c>RunAsPlatform</c> so ADR-0008 tenant filters are bypassed.
/// </summary>
public sealed class MonotributoRollingIngresoQuery : IMonotributoRollingIngresoQuery
{
    private const string ProductionEnvironment = "Production";

    /// <summary>
    /// Digit-only CUIT comparison used in the issuer lookup and composed into the rolling sums.
    /// </summary>
    internal const string IssuerCuitDigitsSql =
        """regexp_replace("Cuit", '[^0-9]', '', 'g')""";

    private readonly PosDbContext _db;
    private readonly BillingOptions _billing;

    public MonotributoRollingIngresoQuery(PosDbContext db, IOptions<BillingOptions> billing)
    {
        _db = db;
        _billing = billing.Value;
    }

    public async Task<MonotributoRollingIngresoSnapshot> GetSnapshotAsync(
        DateOnly fromInclusiveArt,
        DateOnly toInclusiveArt,
        CancellationToken cancellationToken = default)
    {
        if (!MonotributoIssuerCuit.TryNormalize(_billing.MonotributoIssuerCuit, out var cuit))
            return new MonotributoRollingIngresoSnapshot(0m, null, IssuerFound: false);

        var issuerIds = MatchingProductionIssuerIds(cuit);
        if (!await issuerIds.AnyAsync(cancellationToken).ConfigureAwait(false))
            return new MonotributoRollingIngresoSnapshot(0m, null, IssuerFound: false);

        var fc = await _db.PlatformSubscriptionInvoices
            .AsNoTracking()
            .Where(i =>
                i.Status == PlatformSubscriptionInvoiceStatus.Authorized
                && i.Cae != null
                && i.CbteFch != null
                && i.CbteFch >= fromInclusiveArt
                && i.CbteFch <= toInclusiveArt
                && i.Environment == ProductionEnvironment
                && issuerIds.Contains(i.IssuerId)
                && i.CbteTipo == PlatformFacturaCMoney.FacturaCCbteTipo)
            .SumAsync(i => (decimal?)i.AmountArs, cancellationToken)
            .ConfigureAwait(false) ?? 0m;

        var firstFc = await _db.PlatformSubscriptionInvoices
            .AsNoTracking()
            .Where(i =>
                i.Status == PlatformSubscriptionInvoiceStatus.Authorized
                && i.Cae != null
                && i.CbteFch != null
                && i.Environment == ProductionEnvironment
                && issuerIds.Contains(i.IssuerId)
                && i.CbteTipo == PlatformFacturaCMoney.FacturaCCbteTipo)
            .Select(i => i.CbteFch)
            .OrderBy(d => d)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        var nc = await _db.PlatformSubscriptionCreditNotes
            .AsNoTracking()
            .Where(n =>
                n.Status == PlatformSubscriptionInvoiceStatus.Authorized
                && n.Cae != null
                && n.CbteFch != null
                && n.CbteFch >= fromInclusiveArt
                && n.CbteFch <= toInclusiveArt
                && n.Environment == ProductionEnvironment
                && issuerIds.Contains(n.IssuerId)
                && n.CbteTipo == PlatformFacturaCMoney.NotaCreditoCCbteTipo)
            .SumAsync(n => (decimal?)n.AmountArs, cancellationToken)
            .ConfigureAwait(false) ?? 0m;

        return new MonotributoRollingIngresoSnapshot(
            MonotributoRollingIngresoMath.NetIngresoBrutoArs(fc, nc),
            firstFc,
            IssuerFound: true);
    }

    /// <summary>
    /// Production issuers whose stored CUIT digits match <paramref name="cuitDigits"/>.
    /// Composed into the rolling invoice/NC queries so both the lookup and the sums
    /// use <c>regexp_replace("Cuit", '[^0-9]', '', 'g') = @cuit</c>.
    /// </summary>
    private IQueryable<Guid> MatchingProductionIssuerIds(string cuitDigits) =>
        _db.PlatformFiscalIssuers
            .FromSqlInterpolated($"""
                SELECT "Id", "Code", "Cuit", "LegalName", "IvaCondition", "DefaultInvoiceLetter",
                       "DefaultCbteTipo", "DefaultCreditNoteCbteTipo", "ManualPointOfSale",
                       "AutomatedRecePointOfSale", "Environment", "IssuingMode",
                       "KeyVaultCertName", "KeyVaultCertVersion", "IsActive",
                       "CreatedAt", "UpdatedAt", xmin
                FROM public."PlatformFiscalIssuers"
                WHERE "Environment" = {ProductionEnvironment}
                  AND regexp_replace("Cuit", '[^0-9]', '', 'g') = {cuitDigits}
                """)
            .AsNoTracking()
            .Select(i => i.Id);
}
