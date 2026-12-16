using ArggonStores.Shared.Store;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class StockVersionService : IStockVersionService
{
    private readonly IApiClient _apiClient;
    private readonly IQueryCacheService _cache;
    private readonly IBroadcastChannelService _broadcastChannel;
    private readonly IAuthState _authState;

    private static readonly QueryOptions VersionOptions = new()
    {
        StaleTime = TimeSpan.FromSeconds(3),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(10),
        RetryCount = 1,
    };

    public StockVersionService(IApiClient apiClient, IQueryCacheService cache, IBroadcastChannelService broadcastChannel, IAuthState authState)
    {
        _apiClient = apiClient;
        _cache = cache;
        _broadcastChannel = broadcastChannel;
        _authState = authState;
        _broadcastChannel.OnMessage += OnBroadcastMessage;
    }

    public async Task<string> GetAsync(Guid? storeId, CancellationToken ct = default)
    {
        if (!storeId.HasValue)
        {
            return "0";
        }

        var key = VersionKey(storeId.Value);
        var result = await _cache.GetOrFetchAsync(key,
            () => _apiClient.GetAsync<StockVersionResponse>($"/api/stores/{storeId}/version", ct),
            VersionOptions,
            ct);

        return result.IsError || string.IsNullOrEmpty(result.Data?.StockVersion) ? "0" : result.Data!.StockVersion;
    }

    public void Invalidate(Guid? storeId)
    {
        if (storeId.HasValue)
        {
            _cache.Remove(VersionKey(storeId.Value));
        }
    }

    private void OnBroadcastMessage(string type)
    {
        if (type == "stock-changed")
        {
            Invalidate(Guid.TryParse(_authState.StoreId, out var storeId) ? storeId : null);
        }
    }

    private static string VersionKey(Guid storeId) => $"stock:version:{storeId}";
}
