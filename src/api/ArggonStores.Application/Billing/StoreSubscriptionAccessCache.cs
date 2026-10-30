using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using Microsoft.Extensions.Caching.Memory;

namespace ArggonStores.Application.Billing;

public sealed class StoreSubscriptionAccessCache : IStoreSubscriptionAccessCache
{
    public static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(30);

    private readonly IStoreSubscriptionRepository _subscriptions;
    private readonly IMemoryCache _cache;
    private readonly ITenantContext _tenant;

    public StoreSubscriptionAccessCache(
        IStoreSubscriptionRepository subscriptions,
        IMemoryCache cache,
        ITenantContext tenant)
    {
        _subscriptions = subscriptions;
        _cache = cache;
        _tenant = tenant;
    }

    public async Task<StoreSubscriptionView?> GetAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var key = CacheKey(storeId);
        if (_cache.TryGetValue(key, out StoreSubscriptionView? cached))
            return cached;

        // StoreSubscription is ITenantScoped (#1006 S2). Callers (gate, hub, login,
        // publisher) may run before ambient tenant is set or outside a request —
        // always arm the looked-up store for the read (same-store re-entry is OK).
        StoreSubscriptionView? view;
        using (_tenant.RunAs(storeId, "store-subscription-access-cache"))
        {
            var sub = await _subscriptions.GetByStoreIdAsync(storeId, cancellationToken);
            view = sub is null ? null : StoreSubscriptionView.From(sub);
        }

        _cache.Set(key, view, CacheTtl);
        return view;
    }

    public void Invalidate(Guid storeId) => _cache.Remove(CacheKey(storeId));

    private static string CacheKey(Guid storeId) => $"store-access:{storeId:N}";
}
