using System.Net;
using System.Threading.RateLimiting;
using ArggonStores.Api.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.RateLimiting;



















public class StorefrontPaymentPreferenceLimiterStoreTests
{





    private static readonly TimeSpan ShortIpWindow = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ShortTokenWindow = TimeSpan.FromSeconds(1);

    [Fact]
    public void Prune_IsGatedToOncePerInterval()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var store = new StorefrontPaymentPreferenceLimiterStore(clock);


        store.PruneIdleLimiters(ShortIpWindow, ShortTokenWindow, nowMilliseconds: 10_000);



        store.TokenLimiters["token-a"] = CreateIdleLimiter(clock, ShortTokenWindow);
        store.PruneIdleLimiters(ShortIpWindow, ShortTokenWindow, nowMilliseconds: 10_500);
        Assert.Single(store.TokenLimiters);


        store.PruneIdleLimiters(ShortIpWindow, ShortTokenWindow, nowMilliseconds: 11_500);
        Assert.Empty(store.TokenLimiters);
    }

    [Fact]
    public void Prune_RemovesLimitersIdleBeyondTwiceTheirWindow()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var store = new StorefrontPaymentPreferenceLimiterStore(clock);




        store.IpLimiters["ip-untouched"] = new TimeProviderFixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit = 1,
            Window = ShortIpWindow,
            QueueLimit = 0
        }, clock);


        clock.Advance(TimeSpan.FromSeconds(3.3));

        store.PruneIdleLimiters(ShortIpWindow, ShortTokenWindow, Environment.TickCount64);

        Assert.Empty(store.IpLimiters);
    }

    [Fact]
    public void PrunedIpLimiter_IsRecreatedWithFreshBudget()
    {


        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var config = BuildConfig(ipPermits: 1, ipWindowSeconds: 1);
        var store = new StorefrontPaymentPreferenceLimiterStore(clock);

        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.77")));
        Assert.False(AcquirePermit(store, config, CreateContext("203.0.113.77")));





        clock.Advance(ShortIpWindow + TimeSpan.FromMilliseconds(100));
        clock.Advance(TimeSpan.FromSeconds(2.5));


        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.78")));
        Assert.False(store.IpLimiters.ContainsKey("203.0.113.77"));


        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.77")));
    }

    [Fact]
    public void PrunedTokenLimiter_IsRecreatedWithFreshBudget()
    {
        var config = BuildConfig(tokenPermits: 1, tokenWindowSeconds: 1);
        var store = new StorefrontPaymentPreferenceLimiterStore(new FakeTimeProvider(DateTimeOffset.UtcNow));
        var validator = new FixedTokenValidator("token-fresh-budget");

        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.80", "token-fresh-budget"), validator));
        Assert.False(AcquirePermit(store, config, CreateContext("203.0.113.80", "token-fresh-budget"), validator));










        Assert.True(store.TokenLimiters.TryRemove("token-fresh-budget", out _));


        Assert.True(AcquirePermit(store, config, CreateContext("203.0.113.82", "token-fresh-budget"), validator));
    }








    private static TimeProviderFixedWindowRateLimiter CreateIdleLimiter(FakeTimeProvider clock, TimeSpan window)
    {
        var limiter = new TimeProviderFixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit = 1,
            Window = window,
            QueueLimit = 0
        }, clock);
        Assert.True(limiter.AttemptAcquire().IsAcquired);
        clock.Advance(window + TimeSpan.FromMilliseconds(100));
        clock.Advance(TimeSpan.FromSeconds(2.5));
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
