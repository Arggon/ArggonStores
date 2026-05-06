using ArggonStores.Web.Models;

namespace ArggonStores.Web.Services;

public class ProductService
{
    private readonly ApiClient _apiClient;

    public ProductService(ApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public Task<PaginatedResponse<ProductDto>> GetProductsAsync(int page = 1, int pageSize = 20, string? search = null, string? categoryId = null)
    {
        var query = $"?page={page}&pageSize={pageSize}";
        if (!string.IsNullOrEmpty(search)) query += $"&search={Uri.EscapeDataString(search)}";
        if (!string.IsNullOrEmpty(categoryId)) query += $"&categoryId={categoryId}";
        return _apiClient.GetAsync<PaginatedResponse<ProductDto>>("/api/products" + query);
    }

    public Task<ProductDto> GetProductByBarcodeAsync(string barcode)
        => _apiClient.GetAsync<ProductDto>($"/api/products/barcode/{Uri.EscapeDataString(barcode)}");

    public Task<ProductDto> GetProductAsync(string id)
        => _apiClient.GetAsync<ProductDto>($"/api/products/{id}");

    public Task<List<ProductDto>> GetCatalogAsync()
        => _apiClient.GetAsync<List<ProductDto>>("/api/products/catalog");

    public Task<ProductDetailDto> CreateProductAsync(CreateProductRequest request)
        => _apiClient.PostAsync<ProductDetailDto>("/api/products", request);

    public Task<ProductDetailDto> UpdateProductAsync(string id, UpdateProductRequest request)
        => _apiClient.PutAsync<ProductDetailDto>($"/api/products/{id}", request);

    public Task DeleteProductAsync(string id)
        => _apiClient.DeleteAsync($"/api/products/{id}");
}

public class CategoryService
{
    private readonly ApiClient _apiClient;

    public CategoryService(ApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public Task<List<CategoryListDto>> GetCategoriesAsync()
        => _apiClient.GetAsync<List<CategoryListDto>>("/api/categories");

    public Task<CategoryListDto> GetCategoryAsync(string id)
        => _apiClient.GetAsync<CategoryListDto>($"/api/categories/{id}");

    public Task<CategoryListDto> CreateCategoryAsync(CreateCategoryRequest request)
        => _apiClient.PostAsync<CategoryListDto>("/api/categories", request);

    public Task<CategoryListDto> UpdateCategoryAsync(string id, UpdateCategoryRequest request)
        => _apiClient.PutAsync<CategoryListDto>($"/api/categories/{id}", request);

    public Task DeleteCategoryAsync(string id)
        => _apiClient.DeleteAsync($"/api/categories/{id}");
}
