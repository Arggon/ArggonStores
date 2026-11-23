using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Billing.Monotributo;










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






    private IQueryable<Guid> MatchingProductionIssuerIds(string cuitDigits) =>
        _db.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value"
            FROM public."PlatformFiscalIssuers"
            WHERE "Environment" = {ProductionEnvironment}
              AND regexp_replace("Cuit", '[^0-9]', '', 'g') = {cuitDigits}
            """);
}
