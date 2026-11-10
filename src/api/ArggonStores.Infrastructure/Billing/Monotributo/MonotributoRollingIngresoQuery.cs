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
/// Empty or non-11-digit CUIT fail-closes to an empty snapshot (no all-issuer sum).
/// Caller must <c>RunAsPlatform</c> so ADR-0008 tenant filters are bypassed.
/// </summary>
public sealed class MonotributoRollingIngresoQuery : IMonotributoRollingIngresoQuery
{
    private const string ProductionEnvironment = "Production";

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
        var issuerIds = await ResolveProductionIssuerIdsAsync(cancellationToken).ConfigureAwait(false);
        if (issuerIds.Count == 0)
        {
            return new MonotributoRollingIngresoSnapshot(0m, null);
        }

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
            firstFc);
    }

    private async Task<List<Guid>> ResolveProductionIssuerIdsAsync(CancellationToken cancellationToken)
    {
        // Fail-closed: empty / whitespace / not-11-digit CUIT never sums every issuer.
        // No IsActive filter: a deactivated Production issuer with the same CUIT must
        // still contribute invoices inside the 12-month window (Finance / Data #1255).
        if (!MonotributoIssuerCuit.TryNormalize(_billing.MonotributoIssuerCuit, out var cuit))
            return [];

        return await _db.PlatformFiscalIssuers
            .AsNoTracking()
            .Where(i => i.Environment == ProductionEnvironment && i.Cuit == cuit)
            .Select(i => i.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
