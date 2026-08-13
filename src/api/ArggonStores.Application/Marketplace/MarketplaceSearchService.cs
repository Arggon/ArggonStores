using ArggonStores.Application.Marketplace;
using ArggonStores.Domain.Abstractions;

namespace ArggonStores.Application.Marketplace;

public class MarketplaceSearchService : IMarketplaceSearchService
{
    private readonly IStorefrontProductRepository _storefrontProductRepository;
    private readonly IStoreRepository _storeRepository;
    private readonly IStoreProductPriceResolver _priceResolver;
    private readonly IStoreProductRepository _storeProductRepository;
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IStoreProductPriceRepository _storeProductPriceRepository;

    public MarketplaceSearchService(
        IStorefrontProductRepository storefrontProductRepository,
        IStoreRepository storeRepository,
        IStoreProductPriceResolver priceResolver,
        IStoreProductRepository storeProductRepository,
        IStoreInventoryRepository storeInventoryRepository,
        IStoreProductPriceRepository storeProductPriceRepository)
    {
        _storefrontProductRepository = storefrontProductRepository;
        _storeRepository = storeRepository;
        _priceResolver = priceResolver;
        _storeProductRepository = storeProductRepository;
        _storeInventoryRepository = storeInventoryRepository;
        _storeProductPriceRepository = storeProductPriceRepository;
    }

    public async Task<List<SearchResult>> SearchProductsAsync(string? query, double? lat, double? lng)
    {
        if (string.IsNullOrWhiteSpace(query))
            return [];

        var lowerQuery = query.ToLower();

        var allInventories = await _storeInventoryRepository.GetAllAsync();
        var productIdsWithStock = allInventories
            .Where(i => i.Stock > 0)
            .Select(i => i.ProductId)
            .Distinct()
            .ToList();

        var allProducts = await _storefrontProductRepository.GetAllAsync();
        var matchingProducts = allProducts
            .Where(p => p.IsActive && p.Name.ToLower().Contains(lowerQuery) && productIdsWithStock.Contains(p.Id))
            .ToList();

        var allStoreProducts = await _storeProductRepository.GetAllAsync();
        var allStores = await _storeRepository.GetAllAsync();
        var activeStores = allStores.Where(s => s.IsActive).ToList();

        var results = new List<SearchResult>();

        foreach (var product in matchingProducts)
        {
            var storeProducts = allStoreProducts
                .Where(sp => sp.ProductId == product.Id && sp.IsActive)
                .Join(
                    allInventories.Where(i => i.Stock > 0),
                    sp => new { sp.StoreId, sp.ProductId },
                    i => new { i.StoreId, i.ProductId },
                    (sp, i) => new { sp.StoreId, i.Stock })
                .Join(
                    activeStores,
                    sp => sp.StoreId,
                    s => s.Id,
                    (sp, s) => new { s.Id, s.Name, s.Subdomain, s.Latitude, s.Longitude, sp.Stock })
                .ToList();

            if (storeProducts.Count == 0)
                continue;

            var storeIds = storeProducts.Select(sp => sp.Id).ToList();
            var allPrices = await _storeProductPriceRepository.GetAllAsync();
            var storePrices = allPrices
                .Where(sp => sp.ProductId == product.Id && storeIds.Contains(sp.StoreId))
                .ToDictionary(sp => sp.StoreId, sp => sp.Price);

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
                    Price = storePrices.GetValueOrDefault(sp.Id),
                    Distance = distance
                };
            })
                .Where(r => r.Price > 0)
                .ToList();

            if (storeResults.Count == 0)
                continue;

            if (lat.HasValue && lng.HasValue)
            {
                storeResults = storeResults.OrderBy(s => s.Distance).ToList();
            }

            results.Add(new SearchResult
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Barcode = product.Barcode,
                Price = storeResults.Min(r => r.Price),
                UnitType = product.UnitType.ToString(),
                Stores = storeResults
            });
        }

        return results;
    }

    public async Task<List<StoreProductResult>> GetProductStoresAsync(Guid productId)
    {
        var allProducts = await _storefrontProductRepository.GetAllAsync();
        var product = allProducts
            .Where(p => p.Id == productId && p.IsActive)
            .Select(p => new { p.Id })
            .FirstOrDefault();

        if (product is null)
            return [];

        var allStoreProducts = await _storeProductRepository.GetAllAsync();
        var allInventories = await _storeInventoryRepository.GetAllAsync();
        var allStores = await _storeRepository.GetAllAsync();
        var activeStores = allStores.Where(s => s.IsActive).ToList();

        var storeProducts = allStoreProducts
            .Where(sp => sp.ProductId == productId && sp.IsActive)
            .Join(
                allInventories.Where(i => i.Stock > 0),
                sp => new { sp.StoreId, sp.ProductId },
                i => new { i.StoreId, i.ProductId },
                (sp, i) => new { sp.StoreId, i.Stock })
            .Join(
                activeStores,
                sp => sp.StoreId,
                s => s.Id,
                (sp, s) => new { s.Id, s.Name, s.Subdomain, sp.Stock })
            .ToList();

        var storeIds = storeProducts.Select(sp => sp.Id).ToList();
        var allPrices = await _storeProductPriceRepository.GetAllAsync();
        var storePrices = allPrices
            .Where(sp => sp.ProductId == productId && storeIds.Contains(sp.StoreId))
            .ToDictionary(sp => sp.StoreId, sp => sp.Price);

        return storeProducts.Select(sp => new StoreProductResult
        {
            StoreId = sp.Id,
            StoreName = sp.Name,
            Subdomain = sp.Subdomain,
            Stock = sp.Stock,
            Price = storePrices.GetValueOrDefault(sp.Id)
        })
            .Where(r => r.Price > 0)
            .ToList();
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
