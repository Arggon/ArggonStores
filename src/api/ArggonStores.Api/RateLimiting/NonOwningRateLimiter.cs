using System.Threading.RateLimiting;

namespace ArggonStores.Api.RateLimiting;

/// <summary>
/// Delegates to a shared limiter instance without owning it, so partition
/// cache eviction never disposes a limiter that other partitions still use.
/// </summary>
public sealed class NonOwningRateLimiter(RateLimiter inner) : RateLimiter
{
    public override TimeSpan? IdleDuration => inner.IdleDuration;

    protected override RateLimitLease AttemptAcquireCore(int permitCount) => inner.AttemptAcquire(permitCount);

    protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken) =>
        inner.AcquireAsync(permitCount, cancellationToken);

    public override RateLimiterStatistics GetStatistics() => inner.GetStatistics()!;

    protected override void Dispose(bool disposing)
    {
    }

    protected override ValueTask DisposeAsyncCore() => ValueTask.CompletedTask;
}
