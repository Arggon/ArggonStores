using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Infrastructure.Repositories;

public class StoreProductPriceResolver : IStoreProductPriceResolver
{
    private readonly PosDbContext _context;
    private readonly IDistributedCache _cache;
    private readonly ILogger<StoreProductPriceResolver> _logger;
    private static readonly DistributedCacheEntryOptions CacheOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30)
    };

    private const string VersionKeyPrefix = "cache:price:version:";

    private const int MaxWriteAttempts = 3;
    private static readonly TimeSpan WriteRetryBaseDelay = TimeSpan.FromMilliseconds(50);

    private static readonly DistributedCacheEntryOptions VersionCacheOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1)
    };

    public StoreProductPriceResolver(PosDbContext context, IDistributedCache cache, ILogger<StoreProductPriceResolver>? logger = null)
    {
        _context = context;
        _cache = cache;
        _logger = logger ?? NullLogger<StoreProductPriceResolver>.Instance;
    }






    private async Task<string?> TryGetStringAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            return await _cache.GetStringAsync(key, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Distributed cache read failed for key {CacheKey}; degrading to database", key);
            return null;
        }
    }










    private async Task TrySetAsync(string key, string value, DistributedCacheEntryOptions options, string ttlDescription, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await _cache.SetStringAsync(key, value, options, cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (attempt >= MaxWriteAttempts)
                {
                    _logger.LogError(ex,
                        "Distributed cache write failed for key {CacheKey} after {Attempts} attempts; the database result remains authoritative and the entry stays unwritten until the next successful write ({Ttl})",
                        key, attempt, ttlDescription);
                    return;
                }

                await Task.Delay(WriteRetryBaseDelay * attempt, CancellationToken.None);
            }
        }
    }









    private async Task TryRemoveAsync(string key, string ttlDescription, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await _cache.RemoveAsync(key, cancellationToken);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (attempt >= MaxWriteAttempts)
                {
                    _logger.LogError(ex,
                        "Distributed cache invalidation failed for key {CacheKey} after {Attempts} attempts; the committed mutation remains but clients may serve stale data until the entry expires ({Ttl}) or the next successful invalidation",
                        key, attempt, ttlDescription);
                    return;
                }

                await Task.Delay(WriteRetryBaseDelay * attempt, CancellationToken.None);
            }
        }
    }


























    public async Task<decimal> GetPriceAsync(Guid productId, Guid? storeId, CancellationToken cancellationToken = default)
    {
        var cacheKey = $"cache:price:{productId}:{storeId?.ToString() ?? "default"}";

        var cached = await TryGetStringAsync(cacheKey, cancellationToken);
        if (cached is not null && decimal.TryParse(cached, out var cachedPrice))
            return cachedPrice;

        decimal price = 0m;
        if (storeId.HasValue)
        {
            var storePrice = await _context.StoreProductPrices
                .AsNoTracking()
                .Where(sp => sp.StoreId == storeId.Value && sp.ProductId == productId)
                .Select(sp => (decimal?)sp.Price)
                .FirstOrDefaultAsync(cancellationToken);

            price = storePrice ?? 0m;
        }

        await TrySetAsync(cacheKey, price.ToString(), CacheOptions, "entry TTL 30 seconds", cancellationToken);
        return price;
    }


























    public async Task<Dictionary<Guid, decimal>> GetPricesAsync(IEnumerable<Guid> productIds, Guid? storeId, CancellationToken cancellationToken = default)
    {
        var ids = productIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, decimal>();

        var version = await TryGetStringAsync(VersionKeyPrefix + (storeId?.ToString() ?? "default"), cancellationToken) ?? "0";
        var cacheKey = BuildPricesCacheKey(ids, storeId, version);
        var cached = await TryGetStringAsync(cacheKey, cancellationToken);
        if (cached is not null)
        {
            var deserialized = JsonSerializer.Deserialize<Dictionary<Guid, decimal>>(cached);
            if (deserialized is not null)
                return deserialized;
        }

        var result = new Dictionary<Guid, decimal>();

        if (storeId.HasValue)
        {
            var storePrices = await _context.StoreProductPrices
                .AsNoTracking()
                .Where(sp => sp.StoreId == storeId.Value && ids.Contains(sp.ProductId))
                .ToDictionaryAsync(sp => sp.ProductId, sp => sp.Price, cancellationToken);

            foreach (var id in ids)
            {
                result[id] = storePrices.GetValueOrDefault(id);
            }
        }
        else
        {
            foreach (var id in ids)
            {
                result[id] = 0m;
            }
        }

        var serialized = JsonSerializer.Serialize(result);
        await TrySetAsync(cacheKey, serialized, CacheOptions, "entry TTL 30 seconds", cancellationToken);
        return result;
    }

    public async Task InvalidatePriceCacheAsync(Guid productId, Guid? storeId, CancellationToken cancellationToken = default)
    {







        await TrySetAsync(VersionKeyPrefix + (storeId?.ToString() ?? "default"), Guid.NewGuid().ToString(), VersionCacheOptions, "1 hour TTL", cancellationToken);
        await TryRemoveAsync($"cache:price:{productId}:{storeId?.ToString() ?? "default"}", "30 seconds TTL", cancellationToken);
    }

    private static string BuildPricesCacheKey(List<Guid> ids, Guid? storeId, string version)
    {
        var sorted = ids.OrderBy(id => id).ToList();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(",", sorted)));
        var hashStr = Convert.ToHexString(hash)[..16];
        return $"cache:prices:{storeId?.ToString() ?? "default"}:{version}:{hashStr}";
    }
}
