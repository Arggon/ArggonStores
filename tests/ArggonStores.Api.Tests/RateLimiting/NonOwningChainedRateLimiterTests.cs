using System.Threading.RateLimiting;
using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Tests.RateLimiting;

/// <summary>
/// Pins the chained limiter's lease passthrough and rollback semantics
/// (task-issue-39): the fixed-window IP limiter is chained FIRST because
/// fixed-window leases replenish on dispose while sliding-window leases do
/// not, and when the IP limiter rejects, its lease — with <c>RetryAfter</c>
/// metadata — is what reaches the rejection handler.
/// </summary>
public class NonOwningChainedRateLimiterTests
{
    [Fact]
    public void IpLimiterRejection_SurfacesIpLeaseRetryAfterMetadata()
    {
        using var tokenLimiter = new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromSeconds(60),
            SegmentsPerWindow = 4,
            QueueLimit = 0
        });
        using var ipLimiter = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit = 1,
            Window = TimeSpan.FromSeconds(120),
            QueueLimit = 0
        });
        using var chained = new NonOwningChainedRateLimiter(ipLimiter, tokenLimiter);

        Assert.True(chained.AttemptAcquire().IsAcquired);

        // The token window still has budget; the IP fixed window rejects. The
        // surfaced RetryAfter must be the IP window's remaining time (~120s),
        // not a 60s token-window fallback.
        using var rejected = chained.AttemptAcquire();
        Assert.False(rejected.IsAcquired);
        Assert.True(rejected.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter));
        Assert.InRange(retryAfter.TotalSeconds, 60, 120);
    }

    [Fact]
    public void IpLimiterRejection_DoesNotConsumeTokenPermit()
    {
        using var ipLimiter = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit = 1,
            Window = TimeSpan.FromSeconds(60),
            QueueLimit = 0
        });
        using var tokenLimiter = new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 2,
            Window = TimeSpan.FromSeconds(60),
            SegmentsPerWindow = 4,
            QueueLimit = 0
        });
        using var chained = new NonOwningChainedRateLimiter(ipLimiter, tokenLimiter);

        Assert.True(chained.AttemptAcquire().IsAcquired); // ip 1/1, token 1/2

        // The IP window is exhausted, so the rejection happens on the FIRST
        // chained limiter: the sliding token permit is never taken and cannot
        // be lost to a non-replenishing rollback.
        Assert.False(chained.AttemptAcquire().IsAcquired);
        Assert.True(tokenLimiter.AttemptAcquire().IsAcquired);
    }

    [Fact]
    public void TokenLimiterRejection_RollsBackIpLimiterPermit()
    {
        using var ipLimiter = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromSeconds(60),
            QueueLimit = 0
        });
        using var tokenLimiter = new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 1,
            Window = TimeSpan.FromSeconds(60),
            SegmentsPerWindow = 4,
            QueueLimit = 0
        });
        using var chained = new NonOwningChainedRateLimiter(ipLimiter, tokenLimiter);

        Assert.True(chained.AttemptAcquire().IsAcquired);  // ip 1/5, token 1/1
        Assert.False(chained.AttemptAcquire().IsAcquired); // ip accepts (2/5), token rejects -> rollback

        // The IP permit taken by the rejected attempt must have been rolled back
        // (fixed-window leases replenish on dispose).
        Assert.True(ipLimiter.AttemptAcquire().IsAcquired);
    }
}
