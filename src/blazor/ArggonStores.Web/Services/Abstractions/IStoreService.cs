
namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for store management operations including store CRUD, inventory,
/// product assignment, pricing, and marketplace search.
/// Query methods use the stale-while-revalidate caching pattern.
/// </summary>
public interface IStoreService
{
    /// <summary>Gets all stores accessible to the current user.</summary>
    Task<QueryResult<List<StoreDto>>> GetStoresAsync(CancellationToken ct = default);
    /// <summary>Gets a single store by its ID.</summary>
    Task<QueryResult<StoreDto>> GetStoreAsync(Guid id, CancellationToken ct = default);
    /// <summary>Looks up a store by its subdomain.</summary>
    Task<QueryResult<StoreDto>> GetStoreBySubdomainAsync(string subdomain, CancellationToken ct = default);
    /// <summary>Creates a new store with the specified configuration.</summary>
    Task<StoreDto> CreateStoreAsync(CreateStoreDto request, CancellationToken ct = default);
    /// <summary>Registers a new store (public signup flow).</summary>
    Task<RegisterStoreResponseDto> RegisterStoreAsync(CreateStoreDto request, CancellationToken ct = default);
    /// <summary>Updates an existing store's details.</summary>
    Task<StoreDto> UpdateStoreAsync(Guid id, UpdateStoreDto request, CancellationToken ct = default);
    /// <summary>Deletes a store by its ID.</summary>
    Task DeleteStoreAsync(Guid id, CancellationToken ct = default);
    /// <summary>Gets all products assigned to a store.</summary>
    Task<QueryResult<List<ProductDto>>> GetStoreProductsAsync(Guid storeId, CancellationToken ct = default);
    /// <summary>Assigns a single product to a store.</summary>
    Task AddStoreProductAsync(Guid storeId, Guid productId, CancellationToken ct = default);
    /// <summary>Assigns multiple products to a store in a single request.</summary>
    Task<List<ProductDto>> AddStoreProductsAsync(Guid storeId, List<Guid> productIds, CancellationToken ct = default);
    /// <summary>Removes a product assignment from a store.</summary>
    Task RemoveStoreProductAsync(Guid storeId, Guid productId, CancellationToken ct = default);
    /// <summary>Gets the inventory levels for all products in a store.</summary>
    Task<QueryResult<List<InventoryDto>>> GetStoreInventoryAsync(Guid storeId, CancellationToken ct = default);
    /// <summary>Updates the inventory level for a specific product in a store.</summary>
    Task UpdateInventoryAsync(Guid storeId, Guid productId, UpdateInventoryDto request, CancellationToken ct = default);
    /// <summary>Updates the price of a product in a specific store.</summary>
    Task UpdateStoreProductPriceAsync(Guid storeId, Guid productId, UpdateStoreProductPriceRequest request, CancellationToken ct = default);
    /// <summary>Gets the price history for a product in a store.</summary>
    Task<QueryResult<List<PriceHistoryDto>>> GetPriceHistoryAsync(Guid storeId, Guid productId, CancellationToken ct = default);
    /// <summary>Gets all stores that are publicly visible on the marketplace.</summary>
    Task<QueryResult<List<PublicStoreDto>>> GetPublicStoresAsync(CancellationToken ct = default);
    /// <summary>Gets a public store's details by its subdomain.</summary>
    Task<QueryResult<PublicStoreDto>> GetPublicStoreAsync(string subdomain, CancellationToken ct = default);
    /// <summary>Searches the marketplace for products and stores matching the query.</summary>
    Task<QueryResult<PaginatedResponse<SearchResult>>> SearchMarketplaceAsync(string query, int page = 1, int pageSize = 20, CancellationToken ct = default);
    /// <summary>Gets all stores that carry a specific product.</summary>
    Task<QueryResult<List<StoreProductResult>>> GetProductStoresAsync(Guid productId, CancellationToken ct = default);
}
