using System.Threading.RateLimiting;

namespace ArggonStores.Api.RateLimiting;


















public sealed class NonOwningChainedRateLimiter(RateLimiter first, RateLimiter second) : RateLimiter
{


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


    protected override void Dispose(bool disposing)
    {
    }

    protected override ValueTask DisposeAsyncCore() => ValueTask.CompletedTask;

    private static void Rollback(RateLimitLease lease)
    {


        lease.Dispose();
    }
}
