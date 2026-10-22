using ArggonStores.Shared.Store;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class StoreSettingsService : IStoreSettingsService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;
    private readonly IAuthState _authState;

    public StoreSettingsService(IApiClient apiClient, IQueryCacheService cache, IAuthState authState)
    {
        _apiClient = apiClient;
        _cache = cache;
        _authState = authState;
    }

    private Guid? CurrentStoreId => Guid.TryParse(_authState.StoreId, out var storeId) ? storeId : null;

    // Safe to share across calls because QueryOptions properties are init-only
    // (compiler-enforced immutability) and QueryCacheService only reads them.
    private static readonly QueryOptions SettingsOptions = new()
    {
        StaleTime = TimeSpan.FromMinutes(5),
        RetryCount = 2,
    };

    public Task<QueryResult<StoreSettingsDto>> GetSettingsAsync(CancellationToken ct = default)
    {
        var storeId = CurrentStoreId ?? throw new InvalidOperationException("Store not found");
        var key = QueryKeys.StoreSettings(storeId);
        return _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<StoreSettingsDto>($"/api/stores/{storeId}/settings", ct),
            SettingsOptions,
            ct);
    }

    public Task<StoreSettingsDto> UpdateSettingsAsync(UpdateStoreSettingsRequest request, CancellationToken ct = default)
    {
        var storeId = CurrentStoreId ?? throw new InvalidOperationException("Store not found");
        _cache.InvalidateByPrefix("store");
        _cache.Remove(QueryKeys.StoreSettings(storeId));
        return _apiClient.PutAsync<StoreSettingsDto>($"/api/stores/{storeId}/settings", request, ct);
    }

    public Task<MercadoPagoOAuthAuthorizationUrlDto> GetMercadoPagoAuthorizationUrlAsync(CancellationToken ct = default)
    {
        var storeId = CurrentStoreId ?? throw new InvalidOperationException("Store not found");
        // Security #724: the API returns a one-time start ticket URL (relative to the API).
        // The page navigates the top-level window there, so the API sets its nonce cookie
        // first-party (POS and API are different sites in production).
        return GetStartUrlAsync(storeId, ct);
    }

    private async Task<MercadoPagoOAuthAuthorizationUrlDto> GetStartUrlAsync(Guid storeId, CancellationToken ct)
    {
        var dto = await _apiClient.GetAsync<MercadoPagoOAuthAuthorizationUrlDto>(
            $"/api/stores/{storeId}/settings/mercadopago/oauth/authorize", ct);
        return string.IsNullOrEmpty(dto.AuthorizationUrl)
            ? dto
            : dto with { AuthorizationUrl = _apiClient.ResolveApiUrl(dto.AuthorizationUrl) };
    }
}
