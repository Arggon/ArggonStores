using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Billing.Monotributo;

/// <summary>
/// Platform-scope sum of authorized Factura C − NC C by <c>CbteFch</c> (Finance #974).
/// Caller must <c>RunAsPlatform</c> so ADR-0008 tenant filters are bypassed.
/// </summary>
public sealed class MonotributoRollingIngresoQuery : IMonotributoRollingIngresoQuery
{
    private readonly PosDbContext _db;

    public MonotributoRollingIngresoQuery(PosDbContext db)
    {
        _db = db;
    }

    public async Task<MonotributoRollingIngresoSnapshot> GetSnapshotAsync(
        DateOnly fromInclusiveArt,
        DateOnly toInclusiveArt,
        CancellationToken cancellationToken = default)
    {
        var fc = await _db.PlatformSubscriptionInvoices
            .AsNoTracking()
            .Where(i =>
                i.Status == PlatformSubscriptionInvoiceStatus.Authorized
                && i.Cae != null
                && i.CbteFch != null
                && i.CbteFch >= fromInclusiveArt
                && i.CbteFch <= toInclusiveArt
                && (i.CbteTipo == null || i.CbteTipo == PlatformFacturaCMoney.FacturaCCbteTipo))
            .SumAsync(i => (decimal?)i.AmountArs, cancellationToken)
            .ConfigureAwait(false) ?? 0m;

        var firstFc = await _db.PlatformSubscriptionInvoices
            .AsNoTracking()
            .Where(i =>
                i.Status == PlatformSubscriptionInvoiceStatus.Authorized
                && i.Cae != null
                && i.CbteFch != null
                && (i.CbteTipo == null || i.CbteTipo == PlatformFacturaCMoney.FacturaCCbteTipo))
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
                && (n.CbteTipo == null || n.CbteTipo == PlatformFacturaCMoney.NotaCreditoCCbteTipo))
            .SumAsync(n => (decimal?)n.AmountArs, cancellationToken)
            .ConfigureAwait(false) ?? 0m;

        return new MonotributoRollingIngresoSnapshot(
            MonotributoRollingIngresoMath.NetIngresoBrutoArs(fc, nc),
            firstFc);
    }
}
