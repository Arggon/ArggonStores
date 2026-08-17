using Microsoft.Extensions.Caching.Memory;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Tests.Services;

public class QueryCacheServiceRefreshTest
{
    [Fact]
    public async Task BackgroundRefresh_DoesNotResurrectEntryRemovedWhileInFlight()
    {
        var cache = new QueryCacheService(new MemoryCache(new MemoryCacheOptions()));
        const string key = "products:v1:page=1";

        await cache.GetOrFetchAsync(key, () => Task.FromResult("initial"));

        var fetchStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fetchGate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        Func<Task<string>> fetch = () =>
        {
            fetchStarted.TrySetResult();
            return fetchGate.Task;
        };

        _ = cache.GetOrFetchAsync(key, fetch, new QueryOptions
        {
            StaleTime = TimeSpan.Zero,
            RefetchInterval = TimeSpan.FromSeconds(1)
        });

        await fetchStarted.Task;

        cache.Remove(key);

        fetchGate.SetResult("fresh");

        await WaitForRefreshToSettleAsync(cache, key, TimeSpan.FromSeconds(1));

        Assert.False(cache.IsCached(key));
    }

    private static async Task WaitForRefreshToSettleAsync(QueryCacheService cache, string key, TimeSpan timeout)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            if (cache.IsCached(key))
            {
                return;
            }

            await Task.Delay(10);
        }
    }
}
