using System.Threading.RateLimiting;

namespace ArggonStores.Api.RateLimiting;

/// <summary>
/// Chains two shared limiter instances without owning them: both inner
/// limiters are shared across partitions (token limiters across IPs, IP
/// limiters across tokens), so this wrapper must never dispose them when the
/// partition cache evicts it. Attempt semantics mirror
/// <see cref="ChainedRateLimiter"/>: permits are taken from both limiters and
/// rolled back from the already-acquired ones when a later limiter rejects,
/// and the failed lease (with its Retry-After metadata) is surfaced to the
/// rate limiting middleware's OnRejected handler.
/// <para>
/// Rollback disposes the acquired lease, which replenishes FIXED-window
/// permits; sliding-window leases do not replenish on dispose, so callers
/// should chain the fixed-window limiter FIRST (as the storefront
/// payment-preference policy does) to keep rejections from permanently
/// consuming sliding-window budget (task-issue-39).
/// </para>
/// </summary>
public sealed class NonOwningChainedRateLimiter(RateLimiter first, RateLimiter second) : RateLimiter
{
    // Expose the first limiter's idle state so idle wrappers are pruned from
    // the partition dictionary on the same schedule as the inner limiters.
    public override TimeSpan? IdleDuration => first.IdleDuration;

    protected override RateLimitLease AttemptAcquireCore(int permitCount)
    {
        var firstLease = first.AttemptAcquire(permitCount);
        if (!firstLease.IsAcquired)
        {
            return firstLease;
        }

        var secondLease = second.AttemptAcquire(permitCount);
        if (secondLease.IsAcquired)
        {
            return secondLease;
        }

        Rollback(firstLease);
        return secondLease;
    }

    protected override async ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken)
    {
        var firstLease = await first.AcquireAsync(permitCount, cancellationToken).ConfigureAwait(false);
        if (!firstLease.IsAcquired)
        {
            return firstLease;
        }

        var secondLease = await second.AcquireAsync(permitCount, cancellationToken).ConfigureAwait(false);
        if (secondLease.IsAcquired)
        {
            return secondLease;
        }

        Rollback(firstLease);
        return secondLease;
    }

    public override RateLimiterStatistics GetStatistics() => first.GetStatistics()!;

    // Inner limiters are shared across partitions — never dispose them.
    protected override void Dispose(bool disposing)
    {
    }

    protected override ValueTask DisposeAsyncCore() => ValueTask.CompletedTask;

    private static void Rollback(RateLimitLease lease)
    {
        // Disposing a successful window lease replenishes its permits —
        // this mirrors the BCL ChainedRateLimiter's rollback logic.
        lease.Dispose();
    }
}
