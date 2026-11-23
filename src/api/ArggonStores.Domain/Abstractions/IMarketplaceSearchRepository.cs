namespace ArggonStores.Domain.Abstractions;





public interface IMarketplaceSearchRepository
{
    Task<MarketplacePaginatedResult> SearchAsync(string query, int page, int pageSize, CancellationToken cancellationToken = default);





    Task<List<MarketplaceStoreQueryItem>> GetProductStoresAsync(Guid productId, CancellationToken cancellationToken = default);
}
