using System.Net;
using System.Threading.RateLimiting;
using ArggonStores.Api.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.RateLimiting;

/// <summary>
/// Pins the limiter store's idle-prune behavior (task-issue-39): the sweep is
/// O(n) per map, so it is gated to at most one run per interval — IPv6 rotation
/// creates a new partition per request and an unguarded sweep would cost O(n)
/// per request. Pruned limiters must be recreated with a fresh budget; entries
/// never acquired (null <see cref="RateLimiter.IdleDuration"/>) are kept.
/// </summary>
public class StorefrontPaymentPreferenceLimiterStoreTests
{
    // Tiny windows keep the prune threshold (2x window, measured from when the
    // limiter's window expires) within test-friendly real-time waits: a limiter
    // becomes prunable roughly three windows after its last request, so ~3.3s
    // covers a 1s window; the gate itself is driven with injected timestamps.
    private static readonly TimeSpan ShortIpWindow = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ShortTokenWindow = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan IdleWait = TimeSpan.FromSeconds(3) + TimeSpan.FromMilliseconds(300);

    [Fact]
    public void Prune_IsGatedToOncePerInterval()
    {
        var store = new StorefrontPaymentPreferenceLimiterStore();

        // First sweep runs (timestamps start at 0) and records the sweep time.
        store.PruneIdleLimiters(ShortIpWindow, ShortTokenWindow, nowMilliseconds: 10_000);

        // The entry is idle beyond 2x its window, but a second sweep inside the
        // interval is gated away...
        AddIdleTokenLimiter(store, "token-a");
        Thread.Sleep(IdleWait);
        store.PruneIdleLimiters(ShortIpWindow, ShortTokenWindow, nowMilliseconds: 10_500);
        Assert.Single(store.TokenLimiters);

        // ...and the next sweep after the interval removes it.
        store.PruneIdleLimiters(ShortIpWindow, ShortTokenWindow, nowMilliseconds: 11_500);
        Assert.Empty(store.TokenLimiters);
    }

    [Fact]
    public void Prune_RemovesLimitersIdleBeyondTwiceTheirWindow()
    {
        var store = new StorefrontPaymentPreferenceLimiterStore();
        // A never-acquired limiter still starts its idle clock at creation, so
        // it is pruned like any other untouched entry (it carries no budget
        // state, so recreating it is lossless).
        store.IpLimiters["ip-untouched"] = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit = 1,
            Window = ShortIpWindow,
            QueueLimit = 0
        });
        Thread.Sleep(IdleWait);

        store.PruneIdleLimiters(ShortIpWindow, ShortTokenWindow, Environment.TickCount64);

        Assert.Empty(store.IpLimiters);
    }

    [Fact]
    public async Task PrunedIpLimiter_IsRecreatedWithFreshBudget()
    {
        // Second-granularity windows keep the prune threshold (2x window) inside
        // the test's real-time idle wait.
        var config = BuildConfig(ipPermits: 1, ipWindowSeconds: 1);
        var store = new StorefrontPaymentPreferenceLimiterStore();

        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.77")));
        Assert.False(AcquirePermit(store, config, CreateContext("203.0.113.77"))); // 1/1 permits consumed

        await Task.Delay(IdleWait);

        // A new partition creation sweeps: the idle IP limiter is dropped...
        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.78")));

        // ...and the pruned IP's next request starts from a fresh budget.
        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.77")));
    }

    [Fact]
    public async Task PrunedTokenLimiter_IsRecreatedWithFreshBudget()
    {
        var config = BuildConfig(tokenPermits: 1, tokenWindowSeconds: 1);
        var store = new StorefrontPaymentPreferenceLimiterStore();
        var validator = new FixedTokenValidator("token-fresh-budget");

        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.80", "token-fresh-budget"), validator));
        Assert.False(AcquirePermit(store, config, CreateContext("203.0.113.80", "token-fresh-budget"), validator)); // token window 1/1 consumed

        await Task.Delay(IdleWait);

        // A new partition creation sweeps away the idle token limiter...
        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.81", "other-token"), validator));

        // ...so the same token gets a fresh budget (the IP differs, so the IP
        // limiter is not the constraint).
        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.82", "token-fresh-budget"), validator));
    }

    private static IConfiguration BuildConfig(
        int ipPermits = 30,
        int ipWindowSeconds = 0,
        int tokenPermits = 10,
        int tokenWindowSeconds = 60)
    {
        var settings = new Dictionary<string, string?>
        {
            ["RateLimiting:StorefrontPaymentPreference:Ip:PermitLimit"] = ipPermits.ToString(),
            ["RateLimiting:StorefrontPaymentPreference:Token:PermitLimit"] = tokenPermits.ToString(),
            ["RateLimiting:StorefrontPaymentPreference:Token:WindowSeconds"] = tokenWindowSeconds.ToString()
        };
        if (ipWindowSeconds > 0)
        {
            settings["RateLimiting:StorefrontPaymentPreference:Ip:WindowSeconds"] = ipWindowSeconds.ToString();
        }
        else
        {
            settings["RateLimiting:StorefrontPaymentPreference:Ip:WindowMinutes"] = "15";
        }

        return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    }

    private static HttpContext CreateContext(string ip, string? token = null)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        if (token is not null)
        {
            context.Request.Headers["X-Order-Token"] = token;
        }

        return context;
    }

    /// <summary>
    /// Acquires one permit through the real partitioned-limiter machinery. A
    /// fresh <see cref="PartitionedRateLimiter{HttpContext}"/> per call keeps its
    /// own partition cache empty, so the store's maps decide limiter freshness —
    /// the middleware's long-lived cache would hold the old wrapper past the
    /// store's prune (it evicts only after ~10s idle).
    /// </summary>
    private static bool AcquirePermit(
        StorefrontPaymentPreferenceLimiterStore store,
        IConfiguration config,
        HttpContext context,
        IOrderTokenPartitionValidator? validator = null)
    {
        using var partitioned = PartitionedRateLimiter.Create<HttpContext, string>(
            ctx => store.CreateChainedPartition(ctx, config, validator ?? NullTokenValidator.Instance));
        return partitioned.AttemptAcquire(context, 1).IsAcquired;
    }

    private static void AddIdleTokenLimiter(StorefrontPaymentPreferenceLimiterStore store, string key)
    {
        var limiter = new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 1,
            Window = ShortTokenWindow,
            SegmentsPerWindow = 4,
            QueueLimit = 0
        });
        Assert.True(limiter.AttemptAcquire().IsAcquired); // stamps last-acquire so IdleDuration is measurable
        store.TokenLimiters[key] = limiter;
    }

    private sealed class NullTokenValidator : IOrderTokenPartitionValidator
    {
        public static readonly NullTokenValidator Instance = new();

        public string? TryGetValidatedOrderToken(HttpContext context, string? headerToken) => null;
    }

    private sealed class FixedTokenValidator(string token) : IOrderTokenPartitionValidator
    {
        public string? TryGetValidatedOrderToken(HttpContext context, string? headerToken) => token;
    }
}
