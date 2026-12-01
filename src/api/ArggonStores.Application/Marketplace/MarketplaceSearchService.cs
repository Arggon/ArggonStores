using ArggonStores.Application.Common;
using ArggonStores.Application.Federation;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;

namespace ArggonStores.Application.Marketplace;

public class MarketplaceSearchService : IMarketplaceSearchService
{
    private readonly IMarketplaceSearchRepository _searchRepository;
    private readonly ITenantContext _tenantContext;
    private readonly IFederationDirectoryService? _federationDirectoryService;

    public MarketplaceSearchService(
        IMarketplaceSearchRepository searchRepository,
        ITenantContext tenantContext,
        IFederationDirectoryService? federationDirectoryService = null)
    {
        _searchRepository = searchRepository;
        _tenantContext = tenantContext;
        _federationDirectoryService = federationDirectoryService;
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

        var totalCount = result.TotalCount;

        if (_federationDirectoryService is not null)
        {
            var federatedResults = await _federationDirectoryService.SearchFederatedProductsAsync(query, lat, lng, cancellationToken);
            if (federatedResults.Count > 0)
            {
                MergeFederatedResults(items, federatedResults, lat, lng, normalizedPageSize, ref totalCount);
            }
        }

        return new PaginatedResponse<SearchResult>
        {
            Items = items,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            TotalCount = totalCount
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

    private static void MergeFederatedResults(
        List<SearchResult> items,
        List<SearchResult> federatedResults,
        double? lat,
        double? lng,
        int pageSize,
        ref int totalCount)
    {
        foreach (var federated in federatedResults)
        {
            var matchIndex = items.FindIndex(existing =>
                (!string.IsNullOrWhiteSpace(existing.Barcode)
                    && !string.IsNullOrWhiteSpace(federated.Barcode)
                    && string.Equals(existing.Barcode, federated.Barcode, StringComparison.OrdinalIgnoreCase))
                || string.Equals(existing.ProductName, federated.ProductName, StringComparison.OrdinalIgnoreCase));

            if (matchIndex >= 0)
            {
                var existing = items[matchIndex];
                var mergedStores = existing.Stores.Concat(federated.Stores).ToList();
                if (lat.HasValue && lng.HasValue)
                    mergedStores = mergedStores.OrderBy(s => s.Distance).ToList();

                items[matchIndex] = existing with
                {
                    Price = mergedStores.Min(s => s.Price),
                    Stores = mergedStores
                };
            }
            else
            {
                totalCount++;
                if (items.Count < pageSize)
                    items.Add(federated);
            }
        }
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
