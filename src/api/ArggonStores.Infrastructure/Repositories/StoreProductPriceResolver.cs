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

    private const int MaxWriteAttempts = 3; // initial attempt + 2 retries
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

    /// <summary>
    /// Fail-open cache read (specs/catalog-caching-028): when the distributed cache
    /// is unavailable, price resolution degrades to the database instead of failing
    /// the request.
    /// </summary>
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

    /// <summary>
    /// Best-effort cache write (task-cache-write-paths-unguarded-stale-up-to-ttl-on-failure):
    /// consistent with the fail-open read pattern (specs/catalog-caching-028), a cache
    /// outage must not fail a request whose database work already succeeded. Retries a
    /// bounded number of times, then logs an alert-worthy Error — for read-through fills
    /// subsequent reads keep hitting the database; for version bumps clients may serve
    /// stale prices until the entry expires (see <paramref name="ttlDescription"/>) or
    /// the next successful write refreshes it.
    /// </summary>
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

    /// <summary>
    /// Best-effort cache invalidation (task-cache-write-paths-unguarded-stale-up-to-ttl-on-failure):
    /// callers invalidate only after their price mutation has committed, so throwing here
    /// would fail an already-committed operation without un-staling the cache either way.
    /// Retries a bounded number of times, then logs an alert-worthy Error: clients may
    /// serve stale prices until the entry expires (see <paramref name="ttlDescription"/>)
    /// or the next successful invalidation.
    /// </summary>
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

    /// <summary>
    /// Resolves the effective price of a single product for a store.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Contract (task-define-price-resolver-semantics-for-unscoped-requests):
    /// price resolution requires a store scope. When <paramref name="storeId"/>
    /// is <c>null</c> the request is NOT supported — no database read happens
    /// and <c>0m</c> is returned. A scoped request returns the store's
    /// StoreProductPrice, or <c>0m</c> when the store has no configured price
    /// for the product.
    /// </para>
    /// <para>
    /// If multiple price rows ever match a product, the value of an arbitrary
    /// row is returned — no max/min/base-price rule is applied. The unique
    /// (StoreId, ProductId) index currently guarantees a single row per store
    /// and product, so this caveat only becomes observable if unscoped reading
    /// is ever introduced.
    /// </para>
    /// <para>
    /// Marketplace caveat: before exposing a marketplace without a store, real
    /// unscoped semantics (max/min/base price) must be defined; until then the
    /// unscoped <c>0m</c> result is a placeholder, not a price.
    /// </para>
    /// </remarks>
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

    /// <summary>
    /// Resolves the effective price of a batch of products for a store.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Contract (task-define-price-resolver-semantics-for-unscoped-requests):
    /// price resolution requires a store scope. When <paramref name="storeId"/>
    /// is <c>null</c> the request is NOT supported — no database read happens
    /// and every product id maps to <c>0m</c>. A scoped request maps each id to
    /// the store's StoreProductPrice, or <c>0m</c> when the store has no
    /// configured price for that product.
    /// </para>
    /// <para>
    /// If multiple price rows ever match a product, the value of an arbitrary
    /// row is used — no max/min/base-price rule is applied. The unique
    /// (StoreId, ProductId) index currently guarantees a single row per store
    /// and product, so this caveat only becomes observable if unscoped reading
    /// is ever introduced.
    /// </para>
    /// <para>
    /// Marketplace caveat: before exposing a marketplace without a store, real
    /// unscoped semantics (max/min/base price) must be defined; until then the
    /// unscoped <c>0m</c> results are placeholders, not prices.
    /// </para>
    /// </remarks>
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
        // Bump the version first so readers that read the old version miss the
        // stale batch entry and recompute; stale batch entries keyed by the old
        // version can still be served for the residual <=30s cache window.
        // Both steps are best-effort (task-cache-write-paths-unguarded-stale-up-to-ttl-on-failure):
        // the caller's price mutation has already committed, so a cache outage
        // must not fail the operation — a failed step degrades with an Error log
        // and clients may serve stale prices until the affected entry expires.
        await TrySetAsync(VersionKeyPrefix + (storeId?.ToString() ?? "default"), Guid.NewGuid().ToString(), VersionCacheOptions, "1 hour TTL", cancellationToken);
        await TryRemoveAsync($"cache:price:{productId}:{storeId?.ToString() ?? "default"}", "30 seconds TTL", cancellationToken);
    }

    public async Task InvalidateAllPriceCachesAsync()
    {
    }

    private static string BuildPricesCacheKey(List<Guid> ids, Guid? storeId, string version)
    {
        var sorted = ids.OrderBy(id => id).ToList();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(",", sorted)));
        var hashStr = Convert.ToHexString(hash)[..16];
        return $"cache:prices:{storeId?.ToString() ?? "default"}:{version}:{hashStr}";
    }
}
