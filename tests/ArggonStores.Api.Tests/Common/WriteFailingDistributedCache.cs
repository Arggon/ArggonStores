using Microsoft.Extensions.Caching.Distributed;

namespace ArggonStores.Tests.Common;

/// <summary>
/// IDistributedCache double that simulates a cache outage on the write path:
/// every write (Set/SetAsync and Remove/RemoveAsync) throws. Reads behave like
/// a healthy empty cache. Attempts are counted so tests can assert bounded
/// retry behavior (task-cache-write-paths-unguarded-stale-up-to-ttl-on-failure).
/// Mirrors FailingDistributedCache, which covers the read path.
/// </summary>
public sealed class WriteFailingDistributedCache : IDistributedCache
{
    public int SetAttempts { get; private set; }
    public int RemoveAttempts { get; private set; }
    public List<string> SetKeys { get; } = [];
    public List<string> RemoveKeys { get; } = [];

    public byte[]? Get(string key) => null;
    public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => Task.FromResult<byte[]?>(null);
    public void Refresh(string key) { }
    public Task RefreshAsync(string key, CancellationToken token = default) => Task.CompletedTask;

    public void Remove(string key) => throw new InvalidOperationException("Simulated cache outage on remove.");

    public Task RemoveAsync(string key, CancellationToken token = default)
    {
        RemoveAttempts++;
        RemoveKeys.Add(key);
        throw new InvalidOperationException($"Simulated cache outage on remove of '{key}'.");
    }

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => throw new InvalidOperationException("Simulated cache outage on set.");

    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
    {
        SetAttempts++;
        SetKeys.Add(key);
        throw new InvalidOperationException($"Simulated cache outage on write of '{key}'.");
    }
}
