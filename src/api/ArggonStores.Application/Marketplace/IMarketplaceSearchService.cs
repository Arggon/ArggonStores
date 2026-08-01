
namespace ArggonStores.Application.Marketplace;

public interface IMarketplaceSearchService
{
    Task<List<SearchResult>> SearchProductsAsync(string? query, double? lat, double? lng);
    Task<List<StoreProductResult>> GetProductStoresAsync(Guid productId);
}
