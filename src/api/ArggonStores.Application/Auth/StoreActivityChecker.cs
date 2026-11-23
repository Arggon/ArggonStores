using ArggonStores.Domain.Abstractions;
using Microsoft.Extensions.Caching.Memory;

namespace ArggonStores.Application.Auth;








public interface IStoreActivityChecker
{
    Task<bool> IsActiveAsync(Guid storeId, CancellationToken cancellationToken = default);
    void Invalidate(Guid storeId);
}

public sealed class StoreActivityChecker : IStoreActivityChecker
{
    public static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(30);

    private readonly IStoreRepository _storeRepository;
    private readonly IMemoryCache _cache;

    public StoreActivityChecker(IStoreRepository storeRepository, IMemoryCache cache)
    {
        _storeRepository = storeRepository;
        _cache = cache;
    }

    public async Task<bool> IsActiveAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var key = CacheKey(storeId);
        if (_cache.TryGetValue(key, out bool active))
            return active;

        var store = await _storeRepository.GetByIdAsync(storeId, cancellationToken);

        active = store is { IsActive: true };
        _cache.Set(key, active, CacheTtl);
        return active;
    }

    public void Invalidate(Guid storeId) => _cache.Remove(CacheKey(storeId));

    private static string CacheKey(Guid storeId) => $"store-active:{storeId:N}";
}
