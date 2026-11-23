using Microsoft.Extensions.Caching.Distributed;

namespace ArggonStores.Tests.Common;







public sealed class FailingDistributedCache : IDistributedCache
{
    public int ReadAttempts { get; private set; }
    public int WriteAttempts { get; private set; }
    public List<string> SetKeys { get; } = [];

    public byte[]? Get(string key)
    {
        ReadAttempts++;
        throw new InvalidOperationException($"Simulated cache outage on read of '{key}'.");
    }

    public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
    {
        ReadAttempts++;
        throw new InvalidOperationException($"Simulated cache outage on read of '{key}'.");
    }

    public void Refresh(string key) => throw new InvalidOperationException("Simulated cache outage.");

    public Task RefreshAsync(string key, CancellationToken token = default) => throw new InvalidOperationException("Simulated cache outage.");

    public void Remove(string key) => throw new InvalidOperationException("Simulated cache outage on remove.");

    public Task RemoveAsync(string key, CancellationToken token = default)
    {
        WriteAttempts++;
        return Task.CompletedTask;
    }

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => throw new InvalidOperationException("Simulated cache outage on set.");

    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
    {
        WriteAttempts++;
        SetKeys.Add(key);
        return Task.CompletedTask;
    }
}
