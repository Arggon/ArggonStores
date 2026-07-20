using ArggonStores.Web.Models;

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
    Task<QueryResult<StoreDto>> GetStoreAsync(string id);
    /// <summary>Looks up a store by its subdomain.</summary>
    Task<QueryResult<StoreDto>> GetStoreBySubdomainAsync(string subdomain);
    /// <summary>Creates a new store with the specified configuration.</summary>
    Task<StoreDto> CreateStoreAsync(CreateStoreDto request);
    /// <summary>Registers a new store (public signup flow).</summary>
    Task<RegisterStoreResponseDto> RegisterStoreAsync(RegisterStoreRequest request);
    /// <summary>Updates an existing store's details.</summary>
    Task<StoreDto> UpdateStoreAsync(string id, UpdateStoreDto request);
    /// <summary>Deletes a store by its ID.</summary>
    Task DeleteStoreAsync(string id);
    /// <summary>Gets all products assigned to a store.</summary>
    Task<QueryResult<List<ProductDto>>> GetStoreProductsAsync(string storeId);
    /// <summary>Assigns a single product to a store.</summary>
    Task AddStoreProductAsync(string storeId, string productId);
    /// <summary>Assigns multiple products to a store in a single request.</summary>
    Task<List<ProductDto>> AddStoreProductsAsync(string storeId, List<string> productIds);
    /// <summary>Removes a product assignment from a store.</summary>
    Task RemoveStoreProductAsync(string storeId, string productId);
    /// <summary>Gets the inventory levels for all products in a store.</summary>
    Task<QueryResult<List<InventoryDto>>> GetStoreInventoryAsync(string storeId);
    /// <summary>Updates the inventory level for a specific product in a store.</summary>
    Task UpdateInventoryAsync(string storeId, string productId, UpdateInventoryDto request);
    /// <summary>Updates the price of a product in a specific store.</summary>
    Task UpdateStoreProductPriceAsync(string storeId, string productId, UpdateStoreProductPriceRequest request);
    /// <summary>Gets the price history for a product in a store.</summary>
    Task<QueryResult<List<PriceHistoryDto>>> GetPriceHistoryAsync(string storeId, string productId);
    /// <summary>Gets all stores that are publicly visible on the marketplace.</summary>
    Task<QueryResult<List<PublicStoreDto>>> GetPublicStoresAsync();
    /// <summary>Gets a public store's details by its subdomain.</summary>
    Task<QueryResult<PublicStoreDto>> GetPublicStoreAsync(string subdomain);
    /// <summary>Searches the marketplace for products and stores matching the query.</summary>
    Task<QueryResult<List<SearchResult>>> SearchMarketplaceAsync(string query);
    /// <summary>Gets all stores that carry a specific product.</summary>
    Task<QueryResult<List<StoreProductResult>>> GetProductStoresAsync(string productId);
}
