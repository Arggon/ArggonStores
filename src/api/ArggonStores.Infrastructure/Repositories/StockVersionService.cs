using ArggonStores.Domain.Abstractions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Infrastructure.Repositories;

public class StockVersionService : IStockVersionService
{
    private readonly IDistributedCache _cache;
    private readonly ILogger<StockVersionService> _logger;

    private const string VersionKeyPrefix = "cache:stock:version:";

    private static readonly DistributedCacheEntryOptions VersionCacheOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1)
    };

    public StockVersionService(IDistributedCache cache, ILogger<StockVersionService>? logger = null)
    {
        _cache = cache;
        _logger = logger ?? NullLogger<StockVersionService>.Instance;
    }

    public async Task<string> GetAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        // Fail-open (specs/catalog-caching-028): a cache outage degrades to the
        // default version "0" instead of failing the read.
        try
        {
            return await _cache.GetStringAsync(VersionKeyPrefix + storeId, cancellationToken) ?? "0";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Distributed cache read failed for stock version key {CacheKey}; degrading to default version", VersionKeyPrefix + storeId);
            return "0";
        }
    }

    public async Task BumpAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        await _cache.SetStringAsync(VersionKeyPrefix + storeId, Guid.NewGuid().ToString(), VersionCacheOptions, cancellationToken);
    }
}
