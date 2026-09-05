using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Services;

public class StoreCacheService
{
    private readonly IQueryCacheService _cache;
    private readonly IStockVersionService _stockVersionService;
    private readonly IBroadcastChannelService _broadcastChannel;

    public StoreCacheService(IQueryCacheService cache, IStockVersionService stockVersionService, IBroadcastChannelService broadcastChannel)
    {
        _cache = cache;
        _stockVersionService = stockVersionService;
        _broadcastChannel = broadcastChannel;
    }

    public Task<QueryResult<T>> GetOrFetchAsync<T>(string key, Func<Task<T>> fetchFn, QueryOptions? options = null, CancellationToken ct = default)
        => _cache.GetOrFetchAsync(key, fetchFn, options, ct);

    public void InvalidateByPrefix(string prefix) => _cache.InvalidateByPrefix(prefix);

    public void Remove(string key) => _cache.Remove(key);

    public async Task<string> GetStockVersionedKeyAsync(string baseKey, Guid storeId, CancellationToken ct = default)
    {
        var version = await _stockVersionService.GetAsync(storeId, ct);
        return $"{baseKey}:{version}";
    }

    public async Task InvalidateStockAsync(Guid storeId)
    {
        _stockVersionService.Invalidate(storeId);
        await _broadcastChannel.PostMessageAsync("stock-changed");
    }
}
