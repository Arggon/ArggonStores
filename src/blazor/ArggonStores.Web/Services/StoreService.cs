using ArggonStores.Web.Models;

namespace ArggonStores.Web.Services;

public class StoreService
{
    private readonly ApiClient _apiClient;

    public StoreService(ApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public Task<List<StoreDto>> GetStoresAsync()
        => _apiClient.GetAsync<List<StoreDto>>("/api/stores");

    public Task<StoreDto> GetStoreAsync(string id)
        => _apiClient.GetAsync<StoreDto>($"/api/stores/{id}");

    public Task<StoreDto> GetStoreBySubdomainAsync(string subdomain)
        => _apiClient.GetAsync<StoreDto>($"/api/stores/subdomain/{subdomain}");

    public Task<StoreDto> CreateStoreAsync(CreateStoreDto request)
        => _apiClient.PostAsync<StoreDto>("/api/stores", request);

    public Task<RegisterStoreResponseDto> RegisterStoreAsync(RegisterStoreRequest request)
        => _apiClient.PublicPostAsync<RegisterStoreResponseDto>("/api/stores/register", request);

    public Task<StoreDto> UpdateStoreAsync(string id, UpdateStoreDto request)
        => _apiClient.PutAsync<StoreDto>($"/api/stores/{id}", request);

    public Task DeleteStoreAsync(string id)
        => _apiClient.DeleteAsync($"/api/stores/{id}");

    public Task<List<ProductDto>> GetStoreProductsAsync(string storeId)
        => _apiClient.GetAsync<List<ProductDto>>($"/api/stores/{storeId}/products");

    public Task AddStoreProductAsync(string storeId, string productId)
        => _apiClient.PostAsync<object>($"/api/stores/{storeId}/products", new { ProductIds = new List<string> { productId } });

    public Task<List<ProductDto>> AddStoreProductsAsync(string storeId, List<string> productIds)
        => _apiClient.PostAsync<List<ProductDto>>($"/api/stores/{storeId}/products", new { ProductIds = productIds });

    public Task RemoveStoreProductAsync(string storeId, string productId)
        => _apiClient.DeleteAsync($"/api/stores/{storeId}/products/{productId}");

    public Task<List<InventoryDto>> GetStoreInventoryAsync(string storeId)
        => _apiClient.GetAsync<List<InventoryDto>>($"/api/stores/{storeId}/inventory");

    public Task UpdateInventoryAsync(string storeId, string productId, UpdateInventoryDto request)
        => _apiClient.PutAsync<object>($"/api/stores/{storeId}/inventory/{productId}", request);

    public Task UpdateStoreProductPriceAsync(string storeId, string productId, UpdateStoreProductPriceRequest request)
        => _apiClient.PutAsync<object>($"/api/stores/{storeId}/products/{productId}/price", request);

    public Task<List<PriceHistoryDto>> GetPriceHistoryAsync(string storeId, string productId)
        => _apiClient.GetAsync<List<PriceHistoryDto>>($"/api/stores/{storeId}/products/{productId}/price-history");

    public Task<List<PublicStoreDto>> GetPublicStoresAsync()
        => _apiClient.PublicGetAsync<List<PublicStoreDto>>("/api/public/stores");

    public Task<PublicStoreDto> GetPublicStoreAsync(string subdomain)
        => _apiClient.PublicGetAsync<PublicStoreDto>($"/api/public/stores/{subdomain}");

    public Task<List<SearchResult>> SearchMarketplaceAsync(string query)
        => _apiClient.PublicGetAsync<List<SearchResult>>($"/api/marketplace/search?query={Uri.EscapeDataString(query)}");

    public Task<List<StoreProductResult>> GetProductStoresAsync(string productId)
        => _apiClient.GetAsync<List<StoreProductResult>>($"/api/marketplace/products/{productId}/stores");
}
