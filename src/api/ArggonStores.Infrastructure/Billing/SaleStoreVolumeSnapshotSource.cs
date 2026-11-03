using ArggonStores.Application.Billing;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Billing;

/// <summary>
/// Slice 5 GMV from completed POS sales only (StoreId-scoped). Call under <c>RunAs(storeId)</c>.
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

        var sales = await _db.Sales.AsNoTracking()
            .Where(s =>
                s.StoreId == storeId
                && s.Status == SaleStatus.Completed
                && s.CreatedAt >= periodStart
                && s.CreatedAt < periodEnd)
            .Select(s => new { s.CreatedAt, s.Total })
            .ToListAsync(cancellationToken);

        if (sales.Count == 0)
        {
            return new StoreVolumeSnapshot(0m, periodStart, periodEnd, 0);
        }

        var sum = sales.Sum(s => s.Total);
        var first = sales.Min(s => s.CreatedAt);
        var daysCovered = Math.Max(1, (int)Math.Ceiling((periodEnd - first).TotalDays));
        if (daysCovered > windowDays)
            daysCovered = windowDays;

        // GMV_90 = (sum / daysCovered) × 30 when short window; same formula with daysCovered=90 at full.
        var gmv30 = decimal.Round((sum / daysCovered) * 30m, 2, MidpointRounding.AwayFromZero);
        return new StoreVolumeSnapshot(gmv30, periodStart, periodEnd, daysCovered);
    }
}
