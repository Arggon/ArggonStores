using ArggonStores.Application.Billing;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Infrastructure.Billing;

/// <summary>
/// POS Completed sales SUM in SQL under tenant RunAs (Data M1).
/// ART 90-day window ending yesterday; UTC half-open filter (index-friendly).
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

        var window = BandGmvMath.ResolveArtWindow(asOfUtc, windowDays);

        // Data M1: aggregate in SQL — Completed only (Voided always 0).
        var gmv90 = await _db.Sales
            .AsNoTracking()
            .Where(s => s.StoreId == storeId
                        && s.Status == SaleStatus.Completed
                        && s.CreatedAt >= window.StartUtc
                        && s.CreatedAt < window.EndUtc)
            .SumAsync(s => (decimal?)s.Total, cancellationToken) ?? 0m;

        var storeCreated = await _db.Stores
            .AsNoTracking()
            .Where(s => s.Id == storeId)
            .Select(s => (DateTime?)s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var historyDays = storeCreated is { } created
            ? BandGmvMath.ResolveArtHistoryDays(created, asOfUtc)
            : 0;
        // Divisor for §2.2 annualization: min(window, available history), at least 1 when any sales.
        var divisorDays = historyDays > 0
            ? Math.Min(historyDays, windowDays)
            : (gmv90 > 0 ? 1 : windowDays);
        var gmv30 = BandGmvMath.To30DayEquivalent(gmv90, windowDays, divisorDays);

        return new StoreVolumeSnapshot(
            Gmv90Ars: decimal.Round(gmv90, 2, MidpointRounding.AwayFromZero),
            Gmv30DayEquivalentArs: gmv30,
            PeriodStartUtc: window.StartUtc,
            PeriodEndUtc: window.EndUtc,
            WindowStart: window.WindowStart,
            WindowEnd: window.WindowEnd,
            DaysCovered: historyDays);
    }
}
