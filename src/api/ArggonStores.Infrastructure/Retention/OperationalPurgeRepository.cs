using ArggonStores.Application.Retention;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Retention;

/// <summary>
/// #1003b data access. Destructive deletes always include an explicit StoreId predicate
/// (ADR-0008 second check). PaymentTransaction / child rows go through parent StoreId.
/// Never DELETE Stores, Users, fiscal archive, or MerchantAgreement*.
/// </summary>
public sealed class OperationalPurgeRepository : IOperationalPurgeRepository
{
    private readonly PosDbContext _db;

    public OperationalPurgeRepository(PosDbContext db) => _db = db;

    // Children first. Keys match DeleteBatchAsync switch.
    public IReadOnlyList<string> DeleteOrder { get; } =
    [
        "SaleItems",
        "Sales",
        "CashTransactions",
        "CashShifts",
        "StockMovements",
        "OrderAttentionHistory",
        "PaymentTransactions",
        "EcommerceOrderItems",
        "EcommerceOrders",
        "EcommerceCartItems",
        "EcommerceCarts",
        "StoreProductPrices",
        "StoreInventories",
        "StoreProducts",
        "ProductPriceHistories",
        "StoreCustomers",
        "MercadoPagoOAuthStates",
        "WebhookEvents",
        "StoreSettings",
    ];

    public async Task<IReadOnlyList<Guid>> ListCandidateStoreIdsAsync(
        DateTime nowUtc,
        int retentionDays,
        Guid? afterStoreId,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        var cutoff = nowUtc.AddDays(-retentionDays);
        var q = _db.StoreSubscriptions.AsNoTracking()
            .Where(s =>
                (s.Status == SubscriptionStatus.Suspended || s.Status == SubscriptionStatus.Cancelled)
                && s.SuspendedSince != null
                && s.SuspendedSince <= cutoff);
        if (afterStoreId is { } after)
            q = q.Where(s => s.StoreId.CompareTo(after) > 0);

        return await q.OrderBy(s => s.StoreId)
            .Select(s => s.StoreId)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
    }

    public Task<Store?> GetStoreAsync(Guid storeId, CancellationToken cancellationToken = default) =>
        _db.Stores.FirstOrDefaultAsync(s => s.Id == storeId, cancellationToken);

    public async Task<(SubscriptionStatus? Status, DateTime? SuspendedSince)> GetSubscriptionClockAsync(
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        var row = await _db.StoreSubscriptions.AsNoTracking()
            .Where(s => s.StoreId == storeId)
            .Select(s => new { s.Status, s.SuspendedSince })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? (null, null) : (row.Status, row.SuspendedSince);
    }

    public Task<StoreOperationalPurgeState?> GetPurgeStateAsync(Guid storeId, CancellationToken cancellationToken = default) =>
        _db.StoreOperationalPurgeStates.FirstOrDefaultAsync(s => s.StoreId == storeId, cancellationToken);

    public async Task AddPurgeStateAsync(StoreOperationalPurgeState state, CancellationToken cancellationToken = default) =>
        await _db.StoreOperationalPurgeStates.AddAsync(state, cancellationToken);

    public async Task AddAuditAsync(OperationalPurgeStepAudit audit, CancellationToken cancellationToken = default) =>
        await _db.OperationalPurgeStepAudits.AddAsync(audit, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _db.SaveChangesAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<string, int>> ArchiveFiscalAsync(
        Guid storeId,
        string? storeCuit,
        string? storeLegalName,
        string? storeBillingAddress,
        DateOnly fiscalYearEnd,
        DateOnly retainUntil,
        DateTime archivedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        var existingChargeSet = (await _db.FiscalArchiveBillingCharges.AsNoTracking()
            .Where(a => a.StoreId == storeId)
            .Select(a => a.SourceChargeId)
            .ToListAsync(cancellationToken)).ToHashSet();

        var charges = await _db.SubscriptionCharges
            .Where(c => c.StoreId == storeId)
            .ToListAsync(cancellationToken);
        var newCharges = 0;
        foreach (var c in charges)
        {
            if (existingChargeSet.Contains(c.Id))
                continue;
            _db.FiscalArchiveBillingCharges.Add(FiscalArchiveBillingCharge.FromCharge(
                c, storeCuit, storeLegalName, storeBillingAddress, fiscalYearEnd, retainUntil, archivedAtUtc));
            newCharges++;
        }
        counts["FiscalArchiveBillingCharges"] = existingChargeSet.Count + newCharges;

        var existingEventSet = (await _db.FiscalArchiveBillingEvents.AsNoTracking()
            .Where(a => a.StoreId == storeId)
            .Select(a => a.SourceEventId)
            .ToListAsync(cancellationToken)).ToHashSet();

        var events = await _db.StoreSubscriptionEvents
            .Where(e => e.StoreId == storeId)
            .ToListAsync(cancellationToken);
        var newEvents = 0;
        foreach (var e in events)
        {
            if (existingEventSet.Contains(e.Id))
                continue;
            _db.FiscalArchiveBillingEvents.Add(FiscalArchiveBillingEvent.FromEvent(
                e, storeCuit, storeLegalName, storeBillingAddress, fiscalYearEnd, retainUntil, archivedAtUtc));
            newEvents++;
        }
        counts["FiscalArchiveBillingEvents"] = existingEventSet.Count + newEvents;

        var existingPaySet = (await _db.FiscalArchiveMpPayments.AsNoTracking()
            .Where(a => a.StoreId == storeId && a.SourcePaymentTransactionId != null)
            .Select(a => a.SourcePaymentTransactionId!.Value)
            .ToListAsync(cancellationToken)).ToHashSet();

        var payments = await (
            from p in _db.PaymentTransactions
            join o in _db.EcommerceOrders on p.EcommerceOrderId equals o.Id
            where o.StoreId == storeId
            select p).ToListAsync(cancellationToken);
        var newPays = 0;
        foreach (var p in payments)
        {
            if (existingPaySet.Contains(p.Id))
                continue;
            _db.FiscalArchiveMpPayments.Add(FiscalArchiveMpPayment.FromStorefrontPayment(
                storeId, p, storeCuit, storeLegalName, storeBillingAddress, fiscalYearEnd, retainUntil, archivedAtUtc));
            newPays++;
        }
        counts["FiscalArchiveMpPayments"] = existingPaySet.Count + newPays;

        await _db.SaveChangesAsync(cancellationToken);
        return counts;
    }

    public async Task<bool> VerifyArchiveCountsAsync(
        Guid storeId,
        IReadOnlyDictionary<string, int> expected,
        CancellationToken cancellationToken = default)
    {
        var charges = await _db.FiscalArchiveBillingCharges.CountAsync(a => a.StoreId == storeId, cancellationToken);
        var events = await _db.FiscalArchiveBillingEvents.CountAsync(a => a.StoreId == storeId, cancellationToken);
        var pays = await _db.FiscalArchiveMpPayments.CountAsync(a => a.StoreId == storeId, cancellationToken);

        if (expected.TryGetValue("FiscalArchiveBillingCharges", out var ec) && charges < ec)
            return false;
        if (expected.TryGetValue("FiscalArchiveBillingEvents", out var ee) && events < ee)
            return false;
        if (expected.TryGetValue("FiscalArchiveMpPayments", out var ep) && pays < ep)
            return false;
        return true;
    }

    public async Task<int> DeleteBatchAsync(
        Guid storeId,
        string tableKey,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        switch (tableKey)
        {
            case "SaleItems":
                {
                    var ids = await _db.SaleItems
                        .Where(i => _db.Sales.Any(s => s.Id == i.SaleId && s.StoreId == storeId))
                        .Select(i => i.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.SaleItems
                        .Where(i => ids.Contains(i.Id) && _db.Sales.Any(s => s.Id == i.SaleId && s.StoreId == storeId))
                        .ExecuteDeleteAsync(cancellationToken);
                }
            case "Sales":
                {
                    var ids = await _db.Sales.Where(s => s.StoreId == storeId).Select(s => s.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.Sales.Where(s => ids.Contains(s.Id) && s.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "CashTransactions":
                {
                    var ids = await _db.CashTransactions
                        .Where(t => _db.CashShifts.Any(s => s.Id == t.CashShiftId && s.StoreId == storeId))
                        .Select(t => t.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.CashTransactions
                        .Where(t => ids.Contains(t.Id) && _db.CashShifts.Any(s => s.Id == t.CashShiftId && s.StoreId == storeId))
                        .ExecuteDeleteAsync(cancellationToken);
                }
            case "CashShifts":
                {
                    var ids = await _db.CashShifts.Where(s => s.StoreId == storeId).Select(s => s.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.CashShifts.Where(s => ids.Contains(s.Id) && s.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "StockMovements":
                {
                    var ids = await _db.StockMovements.Where(m => m.StoreId == storeId).Select(m => m.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.StockMovements.Where(m => ids.Contains(m.Id) && m.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "OrderAttentionHistory":
                {
                    var ids = await _db.OrderAttentionHistory.Where(h => h.StoreId == storeId).Select(h => h.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.OrderAttentionHistory.Where(h => ids.Contains(h.Id) && h.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "PaymentTransactions":
                {
                    var ids = await _db.PaymentTransactions
                        .Where(p => _db.EcommerceOrders.Any(o => o.Id == p.EcommerceOrderId && o.StoreId == storeId))
                        .Select(p => p.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.PaymentTransactions
                        .Where(p => ids.Contains(p.Id) && _db.EcommerceOrders.Any(o => o.Id == p.EcommerceOrderId && o.StoreId == storeId))
                        .ExecuteDeleteAsync(cancellationToken);
                }
            case "EcommerceOrderItems":
                {
                    var ids = await _db.EcommerceOrderItems
                        .Where(i => _db.EcommerceOrders.Any(o => o.Id == i.EcommerceOrderId && o.StoreId == storeId))
                        .Select(i => i.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.EcommerceOrderItems
                        .Where(i => ids.Contains(i.Id) && _db.EcommerceOrders.Any(o => o.Id == i.EcommerceOrderId && o.StoreId == storeId))
                        .ExecuteDeleteAsync(cancellationToken);
                }
            case "EcommerceOrders":
                {
                    var ids = await _db.EcommerceOrders.Where(o => o.StoreId == storeId).Select(o => o.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.EcommerceOrders.Where(o => ids.Contains(o.Id) && o.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "EcommerceCartItems":
                {
                    var ids = await _db.EcommerceCartItems
                        .Where(i => _db.EcommerceCarts.Any(c => c.Id == i.EcommerceCartId && c.StoreId == storeId))
                        .Select(i => i.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.EcommerceCartItems
                        .Where(i => ids.Contains(i.Id) && _db.EcommerceCarts.Any(c => c.Id == i.EcommerceCartId && c.StoreId == storeId))
                        .ExecuteDeleteAsync(cancellationToken);
                }
            case "EcommerceCarts":
                {
                    var ids = await _db.EcommerceCarts.Where(c => c.StoreId == storeId).Select(c => c.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.EcommerceCarts.Where(c => ids.Contains(c.Id) && c.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "StoreProductPrices":
                {
                    var ids = await _db.StoreProductPrices.Where(p => p.StoreId == storeId).Select(p => p.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.StoreProductPrices.Where(p => ids.Contains(p.Id) && p.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "StoreInventories":
                {
                    var ids = await _db.StoreInventories.Where(i => i.StoreId == storeId).Select(i => i.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.StoreInventories.Where(i => ids.Contains(i.Id) && i.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "StoreProducts":
                {
                    var ids = await _db.StoreProducts.Where(p => p.StoreId == storeId).Select(p => p.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.StoreProducts.Where(p => ids.Contains(p.Id) && p.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "ProductPriceHistories":
                {
                    var ids = await _db.ProductPriceHistories.Where(h => h.StoreId == storeId).Select(h => h.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.ProductPriceHistories.Where(h => ids.Contains(h.Id) && h.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "StoreCustomers":
                {
                    var ids = await _db.StoreCustomers.Where(c => c.StoreId == storeId).Select(c => c.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.StoreCustomers.Where(c => ids.Contains(c.Id) && c.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "MercadoPagoOAuthStates":
                {
                    var ids = await _db.MercadoPagoOAuthStates.Where(s => s.StoreId == storeId).Select(s => s.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.MercadoPagoOAuthStates.Where(s => ids.Contains(s.Id) && s.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "WebhookEvents":
                {
                    var ids = await _db.WebhookEvents.Where(w => w.StoreId == storeId).Select(w => w.Id).Take(batchSize).ToListAsync(cancellationToken);
                    if (ids.Count == 0) return 0;
                    return await _db.WebhookEvents.Where(w => ids.Contains(w.Id) && w.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
                }
            case "StoreSettings":
                return await _db.StoreSettings.Where(s => s.StoreId == storeId).ExecuteDeleteAsync(cancellationToken);
            default:
                throw new InvalidOperationException($"Unknown purge table key: {tableKey}");
        }
    }

    public async Task TombstoneStoreAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var store = await _db.Stores.FirstOrDefaultAsync(s => s.Id == storeId, cancellationToken);
        if (store is null)
            return;
        if (store.IsActive)
            store.Deactivate();
    }

    public async Task DeactivateStoreUsersAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var users = await _db.Users.Where(u => u.StoreId == storeId && u.IsActive).ToListAsync(cancellationToken);
        foreach (var u in users)
            u.IsActive = false;
    }
}
