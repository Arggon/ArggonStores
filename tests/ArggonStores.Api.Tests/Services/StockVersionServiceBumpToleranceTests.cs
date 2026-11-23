using ArggonStores.Infrastructure.Repositories;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Services;








public class StockVersionServiceBumpToleranceTests
{
    private static readonly Guid StoreId = Guid.NewGuid();






    private sealed class FailingWriteDistributedCache : IDistributedCache
    {
        public int WriteAttempts { get; private set; }

        public byte[]? Get(string key) => null;
        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => Task.FromResult<byte[]?>(null);
        public void Refresh(string key) { }
        public Task RefreshAsync(string key, CancellationToken token = default) => Task.CompletedTask;
        public void Remove(string key) { }
        public Task RemoveAsync(string key, CancellationToken token = default) => Task.CompletedTask;
        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => throw new InvalidOperationException("Simulated cache outage on set.");
        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            WriteAttempts++;
            throw new InvalidOperationException($"Simulated cache outage on write of '{key}'.");
        }
    }

    private sealed class CapturingLogger : ILogger<StockVersionService>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }

    [Fact]
    public async Task BumpAsync_CacheWriteThrows_DoesNotThrowAndRetriesBounded()
    {
        var failingCache = new FailingWriteDistributedCache();
        var service = new StockVersionService(failingCache);



        await service.BumpAsync(StoreId);

        Assert.Equal(3, failingCache.WriteAttempts);
    }

    [Fact]
    public async Task BumpAsync_CacheWriteThrows_LogsAlertworthyErrorWithTtl()
    {
        var logger = new CapturingLogger();
        var service = new StockVersionService(new FailingWriteDistributedCache(), logger);

        await service.BumpAsync(StoreId);

        var error = Assert.Single(logger.Entries, e => e.Level == LogLevel.Error);
        Assert.Contains("1 hour TTL", error.Message);
        Assert.Contains(StoreId.ToString(), error.Message);
    }

    [Fact]
    public async Task BumpAsync_CacheHealthy_VersionChanges_Unchanged()
    {
        var cache = new MemoryDistributedCache(
            Options.Create(new MemoryDistributedCacheOptions()),
            NullLoggerFactory.Instance);
        var service = new StockVersionService(cache);

        await service.BumpAsync(StoreId);
        var first = await cache.GetStringAsync($"cache:stock:version:{StoreId}");
        await service.BumpAsync(StoreId);
        var second = await cache.GetStringAsync($"cache:stock:version:{StoreId}");

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task BumpAsync_CancellationRequested_PropagatesOperationCanceled()
    {
        var cache = new CancelledWriteDistributedCache();
        var service = new StockVersionService(cache);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.BumpAsync(StoreId, cts.Token));
    }

    private sealed class CancelledWriteDistributedCache : IDistributedCache
    {
        public byte[]? Get(string key) => null;
        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => Task.FromResult<byte[]?>(null);
        public void Refresh(string key) { }
        public Task RefreshAsync(string key, CancellationToken token = default) => Task.CompletedTask;
        public void Remove(string key) { }
        public Task RemoveAsync(string key, CancellationToken token = default) => Task.CompletedTask;
        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) { }
        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
            => token.IsCancellationRequested
                ? throw new OperationCanceledException(token)
                : Task.CompletedTask;
    }
}
