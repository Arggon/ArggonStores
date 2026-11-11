using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Shared.Store;
using ArggonStores.Web.Models;

namespace ArggonStores.Web.Services;

public class StoreCrudService : IStoreCrudService
{
    private readonly IApiClient _apiClient;
    private readonly StoreCacheService _cache;

    public StoreCrudService(IApiClient apiClient, StoreCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    private static readonly QueryOptions StoreDetailOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(2),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15),
        RetryCount = 2,
    };

    public Task<QueryResult<StoreDto>> GetStoreAsync(Guid id, CancellationToken ct = default)
    {
        var key = QueryKeys.Store(id);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<StoreDto>($"/api/stores/{id}", ct),
            StoreDetailOptions,
            ct);
    }

    public Task<RegisterStoreResponseDto> RegisterStoreAsync(CreateStoreDto request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("stores");
        return _apiClient.PublicPostAsync<RegisterStoreResponseDto>("/api/stores/register", request, ct);
    }

    public Task<MerchantAgreementCurrentVersionsDto> GetAgreementVersionsAsync(string? locale = null, CancellationToken ct = default)
    {
        var q = string.IsNullOrWhiteSpace(locale) ? "" : $"?locale={Uri.EscapeDataString(locale)}";
        return _apiClient.PublicGetAsync<MerchantAgreementCurrentVersionsDto>($"/api/stores/agreement-versions{q}", ct);
    }

    public Task<MerchantAgreementAcceptanceStatusDto> GetAgreementAcceptanceAsync(Guid storeId, CancellationToken ct = default)
        => _apiClient.GetAsync<MerchantAgreementAcceptanceStatusDto>($"/api/stores/{storeId}/agreement-acceptance", ct);

    public async Task<MerchantAgreementAcceptedDocumentDto?> GetAcceptedTermsDocumentAsync(Guid storeId, CancellationToken ct = default)
    {
        try
        {
            return await _apiClient.GetAsync<MerchantAgreementAcceptedDocumentDto>(
                $"/api/stores/{storeId}/agreement-acceptance/terms", ct);
        }
        catch (ApiException ex) when (ex.StatusCode == 404)
        {
            return null;
        }
    }

    public Task<StoreDto> UpdateStoreAsync(Guid id, UpdateStoreDto request, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("stores");
        _cache.Remove(QueryKeys.Store(id));
        return _apiClient.PutAsync<StoreDto>($"/api/stores/{id}", request, ct);
    }

    public Task DeleteStoreAsync(Guid id, CancellationToken ct = default)
    {
        _cache.InvalidateByPrefix("stores");
        _cache.Remove(QueryKeys.Store(id));
        return _apiClient.DeleteAsync($"/api/stores/{id}", ct);
    }
}
