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
    private const int MaxBumpAttempts = 3;
    private static readonly TimeSpan BumpRetryBaseDelay = TimeSpan.FromMilliseconds(50);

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
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await _cache.SetStringAsync(VersionKeyPrefix + storeId, Guid.NewGuid().ToString(), VersionCacheOptions, cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (attempt >= MaxBumpAttempts)
                {







                    _logger.LogError(ex,
                        "Stock version bump failed for store {StoreId} after {Attempts} attempts; the committed mutation remains but clients may serve stale data until the version entry expires (1 hour TTL) or the next successful bump",
                        storeId, attempt);
                    return;
                }

                await Task.Delay(BumpRetryBaseDelay * attempt, CancellationToken.None);
            }
        }
    }
}
