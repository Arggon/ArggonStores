using ArggonStores.Shared;

namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Contract for store management operations including store CRUD, inventory,
/// product assignment, pricing, and marketplace search.
/// Query methods use the stale-while-revalidate caching pattern.
/// </summary>
public interface IStoreService
{
    /// <summary>Gets all stores accessible to the current user.</summary>
    Task<QueryResult<List<StoreDto>>> GetStoresAsync();
    /// <summary>Gets a single store by its ID.</summary>
    Task<QueryResult<StoreDto>> GetStoreAsync(Guid id);
    /// <summary>Looks up a store by its subdomain.</summary>
    Task<QueryResult<StoreDto>> GetStoreBySubdomainAsync(string subdomain);
    /// <summary>Creates a new store with the specified configuration.</summary>
    Task<StoreDto> CreateStoreAsync(CreateStoreDto request);
    /// <summary>Registers a new store (public signup flow).</summary>
    Task<RegisterStoreResponseDto> RegisterStoreAsync(CreateStoreDto request);
    /// <summary>Updates an existing store's details.</summary>
    Task<StoreDto> UpdateStoreAsync(Guid id, UpdateStoreDto request);
    /// <summary>Deletes a store by its ID.</summary>
    Task DeleteStoreAsync(Guid id);
    /// <summary>Gets all products assigned to a store.</summary>
    Task<QueryResult<List<ProductDto>>> GetStoreProductsAsync(Guid storeId);
    /// <summary>Assigns a single product to a store.</summary>
    Task AddStoreProductAsync(Guid storeId, Guid productId);
    /// <summary>Assigns multiple products to a store in a single request.</summary>
    Task<List<ProductDto>> AddStoreProductsAsync(Guid storeId, List<Guid> productIds);
    /// <summary>Removes a product assignment from a store.</summary>
    Task RemoveStoreProductAsync(Guid storeId, Guid productId);
    /// <summary>Gets the inventory levels for all products in a store.</summary>
    Task<QueryResult<List<InventoryDto>>> GetStoreInventoryAsync(Guid storeId);
    /// <summary>Updates the inventory level for a specific product in a store.</summary>
    Task UpdateInventoryAsync(Guid storeId, Guid productId, UpdateInventoryDto request);
    /// <summary>Updates the price of a product in a specific store.</summary>
    Task UpdateStoreProductPriceAsync(Guid storeId, Guid productId, UpdateStoreProductPriceRequest request);
    /// <summary>Gets the price history for a product in a store.</summary>
    Task<QueryResult<List<PriceHistoryDto>>> GetPriceHistoryAsync(Guid storeId, Guid productId);
    /// <summary>Gets all stores that are publicly visible on the marketplace.</summary>
    Task<QueryResult<List<PublicStoreDto>>> GetPublicStoresAsync();
    /// <summary>Gets a public store's details by its subdomain.</summary>
    Task<QueryResult<PublicStoreDto>> GetPublicStoreAsync(string subdomain);
    /// <summary>Searches the marketplace for products and stores matching the query.</summary>
    Task<QueryResult<List<SearchResult>>> SearchMarketplaceAsync(string query);
    /// <summary>Gets all stores that carry a specific product.</summary>
    Task<QueryResult<List<StoreProductResult>>> GetProductStoresAsync(Guid productId);
}
