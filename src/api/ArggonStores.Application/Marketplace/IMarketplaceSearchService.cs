using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;

namespace ArggonStores.Application.Marketplace;

public interface IMarketplaceSearchService
{
    Task<PaginatedResponse<SearchResult>> SearchProductsAsync(string? query, double? lat, double? lng, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    Task<List<StoreProductResult>> GetProductStoresAsync(Guid productId, CancellationToken cancellationToken = default);
}
