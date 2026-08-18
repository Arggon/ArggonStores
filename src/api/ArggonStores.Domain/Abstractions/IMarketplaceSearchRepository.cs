namespace ArggonStores.Domain.Abstractions;

/// <summary>
/// Paginated marketplace product search. Product/stock/store/price filters,
/// ordering, and paging are pushed to the database.
/// </summary>
public interface IMarketplaceSearchRepository
{
    Task<MarketplacePaginatedResult> SearchAsync(string query, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the active stores offering a given product (stock &gt; 0 and price &gt; 0),
    /// or an empty list if the product is not active or has no qualifying store.
    /// </summary>
    Task<List<MarketplaceStoreQueryItem>> GetProductStoresAsync(Guid productId, CancellationToken cancellationToken = default);
}
