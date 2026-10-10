using System.Net;
using System.Threading.RateLimiting;
using ArggonStores.Api.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.RateLimiting;

/// <summary>
/// Pins the limiter store's idle-prune behavior (task-issue-39): the sweep is
/// O(n) per map, so it is gated to at most one run per interval — IPv6 rotation
/// creates a new partition per request and an unguarded sweep would cost O(n)
/// per request. Pruned limiters must be recreated with a fresh budget; entries
/// never acquired (measurable <see cref="RateLimiter.IdleDuration"/>) are pruned
/// like any other untouched entry.
/// <para>
/// Determinism (task-remaining-timing-apitests): the store's clock comes from DI
/// (see <see cref="StorefrontPaymentPreferenceLimiterStore"/>), so the tests run
/// it on a <see cref="FakeTimeProvider"/> and drive idleness and the sweep gate
/// with <see cref="FakeTimeProvider.Advance"/> instead of wall-clock sleeps. The
/// token limiter inside the production chain remains the built-in
/// <see cref="SlidingWindowRateLimiter"/> (no clock seam), so the fresh-budget
/// test drops the entry through the store's own map — exactly what the sweep's
/// removal does — instead of waiting out real time.
/// </para>
/// </summary>
public class StorefrontPaymentPreferenceLimiterStoreTests
{
    // Tiny windows keep the prune threshold (2x window, measured from when the
    // limiter's window expires) small: a limiter becomes prunable roughly three
    // windows after its last request, so a 1s window needs an advance of ~3.3s
    // on the fake clock — an instant, with the same margin the real-time wait
    // used to have.
    private static readonly TimeSpan ShortIpWindow = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ShortTokenWindow = TimeSpan.FromSeconds(1);

    [Fact]
    public void Prune_IsGatedToOncePerInterval()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var store = new StorefrontPaymentPreferenceLimiterStore(clock);

        // First sweep runs (timestamps start at 0) and records the sweep time.
        store.PruneIdleLimiters(ShortIpWindow, ShortTokenWindow, nowMilliseconds: 10_000);

        // An entry idle beyond 2x its window (advanced on the fake clock) is
        // prunable, but a second sweep inside the interval is gated away...
        store.TokenLimiters["token-a"] = CreateIdleLimiter(clock, ShortTokenWindow);
        store.PruneIdleLimiters(ShortIpWindow, ShortTokenWindow, nowMilliseconds: 10_500);
        Assert.Single(store.TokenLimiters);

        // ...and the next sweep after the interval removes it.
        store.PruneIdleLimiters(ShortIpWindow, ShortTokenWindow, nowMilliseconds: 11_500);
        Assert.Empty(store.TokenLimiters);
    }

    [Fact]
    public void Prune_RemovesLimitersIdleBeyondTwiceTheirWindow()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var store = new StorefrontPaymentPreferenceLimiterStore(clock);

        // A never-acquired limiter still starts its idle clock at creation, so
        // it is pruned like any other untouched entry (it carries no budget
        // state, so recreating it is lossless).
        store.IpLimiters["ip-untouched"] = new TimeProviderFixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit = 1,
            Window = ShortIpWindow,
            QueueLimit = 0
        }, clock);
        // Never acquired: the idle clock starts at creation, so one advance is
        // enough to pass the 2x-window prune threshold.
        clock.Advance(TimeSpan.FromSeconds(3.3));

        store.PruneIdleLimiters(ShortIpWindow, ShortTokenWindow, Environment.TickCount64);

        Assert.Empty(store.IpLimiters);
    }

    [Fact]
    public void PrunedIpLimiter_IsRecreatedWithFreshBudget()
    {
        // Second-granularity windows keep the prune threshold (2x window) inside
        // the fake clock's idle advance.
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var config = BuildConfig(ipPermits: 1, ipWindowSeconds: 1);
        var store = new StorefrontPaymentPreferenceLimiterStore(clock);

        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.77")));
        Assert.False(AcquirePermit(store, config, CreateContext("203.0.113.77"))); // 1/1 permits consumed

        // Two-step advance: first let the window expire (the replenish stamps
        // the limiter's idle clock), then accumulate idle time past 2x window.
        // A single Advance past the whole span would coalesce the periodic
        // replenish fires at the final timestamp and stamp idle only there.
        clock.Advance(ShortIpWindow + TimeSpan.FromMilliseconds(100));
        clock.Advance(TimeSpan.FromSeconds(2.5));

        // A new partition creation sweeps: the idle IP limiter is dropped...
        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.78")));
        Assert.False(store.IpLimiters.ContainsKey("203.0.113.77"));

        // ...and the pruned IP's next request starts from a fresh budget.
        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.77")));
    }

    [Fact]
    public void PrunedTokenLimiter_IsRecreatedWithFreshBudget()
    {
        var config = BuildConfig(tokenPermits: 1, tokenWindowSeconds: 1);
        var store = new StorefrontPaymentPreferenceLimiterStore(new FakeTimeProvider(DateTimeOffset.UtcNow));
        var validator = new FixedTokenValidator("token-fresh-budget");

        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.80", "token-fresh-budget"), validator));
        Assert.False(AcquirePermit(store, config, CreateContext("203.0.113.80", "token-fresh-budget"), validator)); // token window 1/1 consumed

        // The token limiter is the built-in SlidingWindowRateLimiter, whose
        // internal clock has no TimeProvider seam (see the remarks on
        // TimeProviderFixedWindowRateLimiter), so the sweep's IdleDuration-based
        // drop cannot be fake-driven for tokens. The sweep's drop and gate
        // behavior is pinned by the other tests in this class; here the entry is
        // dropped through the store's own map — the same removal the sweep
        // performs — to pin what this test is about: the recreated limiter
        // grants a fresh budget (the IP differs, so the IP limiter is not the
        // constraint).
        Assert.True(store.TokenLimiters.TryRemove("token-fresh-budget", out _));

        // ...so the same token gets a fresh budget.
        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.82", "token-fresh-budget"), validator));
    }

    /// <summary>
    /// A limiter whose idle clock runs on the given <see cref="FakeTimeProvider"/>,
    /// advanced past twice its window so the sweep treats it as prunable. The
    /// sweep only reads <see cref="RateLimiter.IdleDuration"/>, so this
    /// clock-driven fixed-window limiter can stand in for a token-map entry even
    /// though production hosts sliding limiters there.
    /// </summary>
    private static TimeProviderFixedWindowRateLimiter CreateIdleLimiter(FakeTimeProvider clock, TimeSpan window)
    {
        var limiter = new TimeProviderFixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit = 1,
            Window = window,
            QueueLimit = 0
        }, clock);
        Assert.True(limiter.AttemptAcquire().IsAcquired); // stamps last-acquire so IdleDuration is measurable
        clock.Advance(window + TimeSpan.FromMilliseconds(100)); // window expires, permits return, idle clock starts
        clock.Advance(TimeSpan.FromSeconds(2.5)); // idle grows past 2x window
        return limiter;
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
