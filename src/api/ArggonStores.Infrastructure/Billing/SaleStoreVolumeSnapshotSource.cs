using ArggonStores.Application.Billing;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Billing;

/// <summary>
/// Slice 5 / PD5 GMV from POS sales only (StoreId-scoped). Call under <c>RunAs(storeId)</c>.
/// §2.1: Completed included; Voided excluded (never overcharge). Ecommerce paid orders and
/// ecommerce partial refunds are out of D2 — tracked as a follow-up issue.
/// §2.2: 90-day rolling sum → 30-day equivalent via <see cref="BandGmvMath"/>.
/// </summary>
public sealed class SaleStoreVolumeSnapshotSource : IStoreVolumeSnapshotSource
{
    private readonly PosDbContext _db;

    public SaleStoreVolumeSnapshotSource(PosDbContext db) => _db = db;

    public async Task<StoreVolumeSnapshot> GetTrailingGmvAsync(
        Guid storeId,
        DateTime asOfUtc,
        int windowDays,
        CancellationToken cancellationToken = default)
    {
        if (asOfUtc.Kind != DateTimeKind.Utc)
            asOfUtc = DateTime.SpecifyKind(asOfUtc.ToUniversalTime(), DateTimeKind.Utc);
        if (windowDays <= 0)
            windowDays = 90;

        var periodEnd = asOfUtc;
        var periodStart = asOfUtc.AddDays(-windowDays);

        // Pull Completed and Voided so NetPosSaleContribution can prove voids never add (and
        // cannot overcharge). PendingSync ignored.
        var sales = await _db.Sales.AsNoTracking()
            .Where(s =>
                s.StoreId == storeId
                && (s.Status == SaleStatus.Completed || s.Status == SaleStatus.Voided)
                && s.CreatedAt >= periodStart
                && s.CreatedAt < periodEnd)
            .Select(s => new { s.Status, s.Total })
            .ToListAsync(cancellationToken);

        var net = sales.Sum(s => BandGmvMath.NetPosSaleContribution(s.Status, s.Total));

        DateTime? storeCreated = await _db.Stores.AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => (DateTime?)s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var historyDays = BandGmvMath.ResolveHistoryDays(
            asOfUtc, periodStart, storeCreated, windowDays);

        if (net == 0m && sales.Count == 0)
            return new StoreVolumeSnapshot(0m, periodStart, periodEnd, 0);

        var gmv30 = BandGmvMath.To30DayEquivalent(net, windowDays, historyDays);
        return new StoreVolumeSnapshot(gmv30, periodStart, periodEnd, historyDays);
    }
}
