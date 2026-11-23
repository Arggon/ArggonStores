using System.Threading.RateLimiting;
using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Tests.RateLimiting;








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

        Assert.True(chained.AttemptAcquire().IsAcquired);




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

        Assert.True(chained.AttemptAcquire().IsAcquired);
        Assert.False(chained.AttemptAcquire().IsAcquired);



        Assert.True(ipLimiter.AttemptAcquire().IsAcquired);
    }
}
