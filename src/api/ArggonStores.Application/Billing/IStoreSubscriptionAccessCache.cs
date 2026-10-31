namespace ArggonStores.Application.Billing;

/// <summary>
/// Loads + caches the subscription view used by the HTTP access gate (#973 Slice 2).
/// TTL matches <c>StoreActivityChecker.CacheTtl</c> (30s). Local-only Invalidate
/// (cross-replica window up to 30s is an accepted trade-off for this slice).
/// </summary>
public interface IStoreSubscriptionAccessCache
{
    Task<StoreSubscriptionView?> GetAsync(Guid storeId, CancellationToken cancellationToken = default);
    void Invalidate(Guid storeId);
}
