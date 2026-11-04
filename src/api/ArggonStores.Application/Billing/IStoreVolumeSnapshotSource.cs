namespace ArggonStores.Application.Billing;

/// <summary>
/// Trusted server-side GMV for band evaluation (T19). Never accepts client volume.
/// D2 / Slice 5: POS <c>Sale</c> Completed totals (sales-bands-proposal §2.1).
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

/// <param name="Gmv90Ars">Raw net POS sum over the ART window (GMV_90).</param>
/// <param name="Gmv30DayEquivalentArs">§2.2: (GMV_90 / historyDays) × 30 when history is full; short history still computed for Suggested UI.</param>
/// <param name="PeriodStartUtc">Inclusive UTC bound (ART midnight of WindowStart).</param>
/// <param name="PeriodEndUtc">Exclusive UTC bound (ART midnight of evaluation day).</param>
/// <param name="WindowStart">First ART calendar date included.</param>
/// <param name="WindowEnd">Last ART calendar date included (yesterday ART).</param>
/// <param name="DaysCovered">ART history days available through yesterday (gates band changes at 90).</param>
public sealed record StoreVolumeSnapshot(
    decimal Gmv90Ars,
    decimal Gmv30DayEquivalentArs,
    DateTime PeriodStartUtc,
    DateTime PeriodEndUtc,
    DateOnly WindowStart,
    DateOnly WindowEnd,
    int DaysCovered);
