namespace ArggonStores.Application.Billing;

/// <summary>
/// Trusted server-side GMV for band evaluation (T19). Never accepts client volume.
/// Slice 5: completed POS <c>Sale</c> totals in the trailing window. Ecommerce paid orders
/// and refund/chargeback netting are follow-ups (flagged for Data / Finance).
/// </summary>
public interface IStoreVolumeSnapshotSource
{
    Task<StoreVolumeSnapshot> GetTrailingGmvAsync(
        Guid storeId,
        DateTime asOfUtc,
        int windowDays,
        CancellationToken cancellationToken = default);
}

/// <param name="Gmv30DayEquivalentArs">
/// <c>(sum included GMV over window / daysCovered) × 30</c> (design-972 §2.6). Zero when no sales.
/// </param>
public sealed record StoreVolumeSnapshot(
    decimal Gmv30DayEquivalentArs,
    DateTime PeriodStartUtc,
    DateTime PeriodEndUtc,
    int DaysCovered);
