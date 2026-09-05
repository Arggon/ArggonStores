using ArggonStores.Shared.Inventory;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class CategoryService : ICategoryService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;

    public CategoryService(IApiClient apiClient, IQueryCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    private static readonly QueryOptions CategoryListOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(5),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30),
        RetryCount = 2,
    };

    public Task<QueryResult<List<CategoryListDto>>> GetCategoriesAsync(CancellationToken ct = default)
    {
        var key = QueryKeys.Categories();
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<List<CategoryListDto>>("/api/categories", ct),
            CategoryListOptions,
            ct);
    }

    public Task<QueryResult<CategoryListDto>> GetCategoryAsync(Guid id, CancellationToken ct = default)
    {
        var key = QueryKeys.Category(id);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<CategoryListDto>($"/api/categories/{id}", ct),
            CategoryListOptions,
            ct);
    }

    public Task<CategoryListDto> CreateCategoryAsync(CreateCategoryRequest request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("categories");
        return _apiClient.PostAsync<CategoryListDto>("/api/categories", request, ct);
    }

    public Task<CategoryListDto> UpdateCategoryAsync(Guid id, UpdateCategoryRequest request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("categories");
        _cache.Remove(QueryKeys.Category(id));
        return _apiClient.PutAsync<CategoryListDto>($"/api/categories/{id}", request, ct);
    }

    public Task DeleteCategoryAsync(Guid id, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("categories");
        _cache.Remove(QueryKeys.Category(id));
        return _apiClient.DeleteAsync($"/api/categories/{id}", ct);
    }
}
