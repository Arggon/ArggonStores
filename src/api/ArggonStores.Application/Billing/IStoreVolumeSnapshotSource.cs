namespace ArggonStores.Application.Billing;

/// <summary>
/// Trusted server-side GMV for band evaluation (T19). Never accepts client volume.
/// D2 / Slice 5: POS <c>Sale</c> Completed totals net of voids (sales-bands-proposal §2.1).
/// Ecommerce paid checkouts are a tracked follow-up (not counted in D2).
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
/// §2.2: <c>(netSum over window / historyDays) × 30</c> with historyDays ≤ window (90).
/// Zero when no included sales.
/// </param>
public sealed record StoreVolumeSnapshot(
    decimal Gmv30DayEquivalentArs,
    DateTime PeriodStartUtc,
    DateTime PeriodEndUtc,
    int DaysCovered);
