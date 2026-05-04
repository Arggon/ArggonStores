using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public interface IStoreProductPriceResolver
{
    Task<decimal> GetPriceAsync(Guid productId, Guid? storeId);
    Task<Dictionary<Guid, decimal>> GetPricesAsync(IEnumerable<Guid> productIds, Guid? storeId);
}

public class StoreProductPriceResolver : IStoreProductPriceResolver
{
    private readonly PosDbContext _context;

    public StoreProductPriceResolver(PosDbContext context)
    {
        _context = context;
    }

    public async Task<decimal> GetPriceAsync(Guid productId, Guid? storeId)
    {
        if (storeId.HasValue)
        {
            var storePrice = await _context.StoreProductPrices
                .AsNoTracking()
                .Where(sp => sp.StoreId == storeId.Value && sp.ProductId == productId)
                .Select(sp => (decimal?)sp.Price)
                .FirstOrDefaultAsync();

            if (storePrice.HasValue)
                return storePrice.Value;
        }

        var basePrice = await _context.Products
            .AsNoTracking()
            .Where(p => p.Id == productId)
            .Select(p => (decimal?)p.Price)
            .FirstOrDefaultAsync();

        return basePrice ?? 0m;
    }

    public async Task<Dictionary<Guid, decimal>> GetPricesAsync(IEnumerable<Guid> productIds, Guid? storeId)
    {
        var ids = productIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, decimal>();

        var result = new Dictionary<Guid, decimal>();

        // Get base prices for all products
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

        return result;
    }
}
