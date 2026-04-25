using ArggonStores.Application.DTOs;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class MarketplaceSearchService
{
    private readonly PosDbContext _context;

    public MarketplaceSearchService(PosDbContext context)
    {
        _context = context;
    }

    public async Task<List<SearchResult>> SearchProductsAsync(string? query, double? lat, double? lng)
    {
        if (string.IsNullOrWhiteSpace(query))
            return [];

        var lowerQuery = query.ToLower();

        var productIdsWithStock = await _context.StoreInventories
            .Where(i => i.Stock > 0)
            .Select(i => i.ProductId)
            .Distinct()
            .ToListAsync();

        var matchingProducts = await _context.Products
            .Where(p => p.IsActive && p.Name.ToLower().Contains(lowerQuery) && productIdsWithStock.Contains(p.Id))
            .ToListAsync();

        var results = new List<SearchResult>();

        foreach (var product in matchingProducts)
        {
            var storeProducts = await _context.StoreProducts
                .Where(sp => sp.ProductId == product.Id && sp.IsActive)
                .Join(
                    _context.StoreInventories.Where(i => i.Stock > 0),
                    sp => new { sp.StoreId, sp.ProductId },
                    i => new { i.StoreId, i.ProductId },
                    (sp, i) => new { sp.StoreId, i.Stock })
                .Join(
                    _context.Stores.Where(s => s.IsActive),
                    sp => sp.StoreId,
                    s => s.Id,
                    (sp, s) => new { s.Id, s.Name, s.Subdomain, s.Latitude, s.Longitude, sp.Stock })
                .ToListAsync();

            if (storeProducts.Count == 0)
                continue;

            var storeResults = storeProducts.Select(sp =>
            {
                double? distance = null;
                if (lat.HasValue && lng.HasValue && sp.Latitude.HasValue && sp.Longitude.HasValue)
                {
                    distance = CalculateDistance(lat.Value, lng.Value, sp.Latitude.Value, sp.Longitude.Value);
                }
                return new StoreProductResult
                {
                    StoreId = sp.Id,
                    StoreName = sp.Name,
                    Subdomain = sp.Subdomain,
                    Stock = sp.Stock,
                    Distance = distance
                };
            }).ToList();

            if (lat.HasValue && lng.HasValue)
            {
                storeResults = storeResults.OrderBy(s => s.Distance).ToList();
            }

            results.Add(new SearchResult
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Barcode = product.Barcode,
                Price = product.Price,
                UnitType = product.UnitType.ToString(),
                Stores = storeResults
            });
        }

        return results;
    }

    public async Task<List<StoreProductResult>> GetProductStoresAsync(Guid productId)
    {
        var productExists = await _context.Products.AnyAsync(p => p.Id == productId && p.IsActive);
        if (!productExists)
            return [];

        var storeProducts = await _context.StoreProducts
            .Where(sp => sp.ProductId == productId && sp.IsActive)
            .Join(
                _context.StoreInventories.Where(i => i.Stock > 0),
                sp => new { sp.StoreId, sp.ProductId },
                i => new { i.StoreId, i.ProductId },
                (sp, i) => new { sp.StoreId, i.Stock })
            .Join(
                _context.Stores.Where(s => s.IsActive),
                sp => sp.StoreId,
                s => s.Id,
                (sp, s) => new StoreProductResult
                {
                    StoreId = s.Id,
                    StoreName = s.Name,
                    Subdomain = s.Subdomain,
                    Stock = sp.Stock
                })
            .ToListAsync();

        return storeProducts;
    }

    private double CalculateDistance(double lat1, double lng1, double lat2, double lng2)
    {
        const double R = 6371;
        var dLat = ToRadians(lat2 - lat1);
        var dLng = ToRadians(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) *
                Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return R * c;
    }

    private double ToRadians(double degrees) => degrees * Math.PI / 180;
}