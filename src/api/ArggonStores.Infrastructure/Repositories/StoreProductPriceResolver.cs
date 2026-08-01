using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

namespace ArggonStores.Infrastructure.Repositories;

public class StoreProductPriceResolver : IStoreProductPriceResolver
{
    private readonly PosDbContext _context;
    private readonly IDistributedCache _cache;
    private static readonly DistributedCacheEntryOptions CacheOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30)
    };

    public StoreProductPriceResolver(PosDbContext context, IDistributedCache cache)
    {
        _context = context;
        _cache = cache;
    }

    public async Task<decimal> GetPriceAsync(Guid productId, Guid? storeId)
    {
        var cacheKey = $"cache:price:{productId}:{storeId?.ToString() ?? "default"}";

        var cached = await _cache.GetStringAsync(cacheKey);
        if (cached is not null && decimal.TryParse(cached, out var cachedPrice))
            return cachedPrice;

        decimal price;
        if (storeId.HasValue)
        {
            var storePrice = await _context.StoreProductPrices
                .AsNoTracking()
                .Where(sp => sp.StoreId == storeId.Value && sp.ProductId == productId)
                .Select(sp => (decimal?)sp.Price)
                .FirstOrDefaultAsync();

            if (storePrice.HasValue)
                price = storePrice.Value;
            else
                price = await GetBasePriceAsync(productId);
        }
        else
        {
            price = await GetBasePriceAsync(productId);
        }

        await _cache.SetStringAsync(cacheKey, price.ToString(), CacheOptions);
        return price;
    }

    public async Task<Dictionary<Guid, decimal>> GetPricesAsync(IEnumerable<Guid> productIds, Guid? storeId)
    {
        var ids = productIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, decimal>();

        var cacheKey = BuildPricesCacheKey(ids, storeId);
        var cached = await _cache.GetStringAsync(cacheKey);
        if (cached is not null)
        {
            var deserialized = JsonSerializer.Deserialize<Dictionary<Guid, decimal>>(cached);
            if (deserialized is not null)
                return deserialized;
        }

        var result = new Dictionary<Guid, decimal>();

        var basePrices = await _context.Products
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Price);

        if (storeId.HasValue)
        {
            var storePrices = await _context.StoreProductPrices
                .AsNoTracking()
                .Where(sp => sp.StoreId == storeId.Value && ids.Contains(sp.ProductId))
                .ToDictionaryAsync(sp => sp.ProductId, sp => sp.Price);

            foreach (var id in ids)
            {
                result[id] = storePrices.TryGetValue(id, out var sp) ? sp : basePrices.GetValueOrDefault(id);
            }
        }
        else
        {
            foreach (var id in ids)
            {
                result[id] = basePrices.GetValueOrDefault(id);
            }
        }

        var serialized = JsonSerializer.Serialize(result);
        await _cache.SetStringAsync(cacheKey, serialized, CacheOptions);
        return result;
    }

    public async Task InvalidatePriceCacheAsync(Guid productId, Guid? storeId)
    {
        await _cache.RemoveAsync($"cache:price:{productId}:{storeId?.ToString() ?? "default"}");
    }

    public async Task InvalidateAllPriceCachesAsync()
    {
    }

    private async Task<decimal> GetBasePriceAsync(Guid productId)
    {
        var basePrice = await _context.Products
            .AsNoTracking()
            .Where(p => p.Id == productId)
            .Select(p => (decimal?)p.Price)
            .FirstOrDefaultAsync();

        return basePrice ?? 0m;
    }

    private static string BuildPricesCacheKey(List<Guid> ids, Guid? storeId)
    {
        var sorted = ids.OrderBy(id => id).ToList();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(",", sorted)));
        var hashStr = Convert.ToHexString(hash)[..16];
        return $"cache:prices:{storeId?.ToString() ?? "default"}:{hashStr}";
    }
}
