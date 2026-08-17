using ArggonStores.Domain.Abstractions;
using Microsoft.Extensions.Caching.Distributed;

namespace ArggonStores.Infrastructure.Repositories;

public class StockVersionService : IStockVersionService
{
    private readonly IDistributedCache _cache;

    private const string VersionKeyPrefix = "cache:stock:version:";

    private static readonly DistributedCacheEntryOptions VersionCacheOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1)
    };

    public StockVersionService(IDistributedCache cache)
    {
        _cache = cache;
    }

    public async Task<string> GetAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        return await _cache.GetStringAsync(VersionKeyPrefix + storeId, cancellationToken) ?? "0";
    }

    public async Task BumpAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        await _cache.SetStringAsync(VersionKeyPrefix + storeId, Guid.NewGuid().ToString(), VersionCacheOptions, cancellationToken);
    }
}
