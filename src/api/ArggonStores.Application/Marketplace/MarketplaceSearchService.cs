using ArggonStores.Application.Common;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;

namespace ArggonStores.Application.Marketplace;

public class MarketplaceSearchService : IMarketplaceSearchService
{
    private readonly IMarketplaceSearchRepository _searchRepository;
    private readonly ITenantContext _tenantContext;

    public MarketplaceSearchService(
        IMarketplaceSearchRepository searchRepository,
        ITenantContext tenantContext)
    {
        _searchRepository = searchRepository;
        _tenantContext = tenantContext;
    }

    public async Task<PaginatedResponse<SearchResult>> SearchProductsAsync(string? query, double? lat, double? lng, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        var (normalizedPage, normalizedPageSize) = Pagination.Normalize(page, pageSize);

        if (string.IsNullOrWhiteSpace(query))
            return new PaginatedResponse<SearchResult>
            {
                Items = [],
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                TotalCount = 0
            };

        // Cross-store public directory (ADR-0008 / #1006 §1.3): elevate only around the query
        // so a staff JWT tenant is restored afterward (Security #1019 P2).
        MarketplacePaginatedResult result;
        using (_tenantContext.RunAsPlatform("marketplace-search"))
        {
            result = await _searchRepository.SearchAsync(query, normalizedPage, normalizedPageSize, cancellationToken);
        }

        var items = result.Items.Select(item =>
        {
            var storeResults = item.Stores
                .Select(s => new StoreProductResult
                {
                    StoreId = s.StoreId,
                    StoreName = s.StoreName,
                    Subdomain = s.Subdomain,
                    Stock = s.Stock,
                    Price = s.Price,
                    Distance = lat.HasValue && lng.HasValue && s.Latitude.HasValue && s.Longitude.HasValue
                        ? CalculateDistance(lat.Value, lng.Value, s.Latitude.Value, s.Longitude.Value)
                        : null
                })
                .ToList();

            if (lat.HasValue && lng.HasValue)
                storeResults = storeResults.OrderBy(s => s.Distance).ToList();

            return new SearchResult
            {
                ProductId = item.ProductId,
                ProductName = item.ProductName,
                Barcode = item.Barcode,
                Price = storeResults.Min(s => s.Price),
                UnitType = item.UnitType,
                Stores = storeResults
            };
        }).ToList();

        return new PaginatedResponse<SearchResult>
        {
            Items = items,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            TotalCount = result.TotalCount
        };
    }

    public async Task<List<StoreProductResult>> GetProductStoresAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        List<MarketplaceStoreQueryItem> stores;
        using (_tenantContext.RunAsPlatform("marketplace-product-stores"))
        {
            stores = await _searchRepository.GetProductStoresAsync(productId, cancellationToken);
        }

        return stores
            .Select(sp => new StoreProductResult
            {
                StoreId = sp.StoreId,
                StoreName = sp.StoreName,
                Subdomain = sp.Subdomain,
                Stock = sp.Stock,
                Price = sp.Price
            })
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
