using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Caching.Memory;
using ArggonStores.Shared.Products;

namespace ArggonStores.Web.Tests.Services;

public class QueryCacheServiceRefreshTest
{
    [Fact]
    public async Task BackgroundRefresh_DoesNotResurrectEntryRemovedWhileInFlight()
    {
        var cache = new QueryCacheService(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);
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

    [Fact]
    public async Task CancelledFetch_IsNotCached_AndDoesNotRetry()
    {
        var cache = new QueryCacheService(new MemoryCache(new MemoryCacheOptions()), NullLogger<QueryCacheService>.Instance);
        const string key = "products:cancelled";

        using var cts = new CancellationTokenSource();
        var fetchStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;

        Func<Task<string>> fetch = async () =>
        {
            attempts++;
            fetchStarted.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cts.Token);
            return "data";
        };

        var fetchTask = cache.GetOrFetchAsync(
            key, fetch, new QueryOptions { RetryCount = 3 }, cts.Token);

        await fetchStarted.Task;
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fetchTask);

        // A cancelled fetch must leave the cache empty and schedule no retry.
        Assert.False(cache.IsCached(key));
        Assert.Equal(1, attempts);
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
