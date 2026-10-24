using ArggonStores.Domain.Abstractions;
using Microsoft.Extensions.Caching.Memory;

namespace ArggonStores.Application.Auth;

/// <summary>
/// Answers "is this staff user's store still active?" for login, refresh and every
/// authenticated request (#928). Results are cached for <see cref="CacheTtl"/> so the
/// per-request check costs one DB read per store per window; <see cref="Invalidate"/>
/// drops the entry when a store is deactivated so the cut-off is immediate on this
/// instance (other instances converge within the TTL).
/// </summary>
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
        // A missing store counts as inactive: fail closed.
        active = store is { IsActive: true };
        _cache.Set(key, active, CacheTtl);
        return active;
    }

    public void Invalidate(Guid storeId) => _cache.Remove(CacheKey(storeId));

    private static string CacheKey(Guid storeId) => $"store-active:{storeId:N}";
}
