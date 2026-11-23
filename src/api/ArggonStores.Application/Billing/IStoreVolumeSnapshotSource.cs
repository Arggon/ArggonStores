namespace ArggonStores.Application.Billing;






public interface IStoreVolumeSnapshotSource
{
    Task<StoreVolumeSnapshot> GetTrailingGmvAsync(
        Guid storeId,
        DateTime asOfUtc,
        int windowDays,
        CancellationToken cancellationToken = default);
}








public sealed record StoreVolumeSnapshot(
    decimal Gmv90Ars,
    decimal Gmv30DayEquivalentArs,
    DateTime PeriodStartUtc,
    DateTime PeriodEndUtc,
    DateOnly WindowStart,
    DateOnly WindowEnd,
    int DaysCovered);
