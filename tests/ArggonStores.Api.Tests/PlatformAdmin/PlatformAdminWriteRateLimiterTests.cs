using System.Security.Claims;
using System.Threading.RateLimiting;
using ArggonStores.Api.Auth.PlatformAdmin;
using ArggonStores.Api.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.PlatformAdmin;

/// <summary>Architect M1 — idle prune + partition cap on the post-auth write limiter.</summary>
public class PlatformAdminWriteRateLimiterTests
{
    private static readonly TimeSpan ShortWindow = TimeSpan.FromSeconds(1);

    [Fact]
    public void Prune_IsGatedToOncePerInterval()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var store = new PlatformAdminWriteRateLimiter(clock);

        store.PruneIdleLimiters(ShortWindow, nowMilliseconds: 10_000);

        store.Limiters["oid-a"] = CreateIdleLimiter(clock, ShortWindow);
        store.PruneIdleLimiters(ShortWindow, nowMilliseconds: 10_500);
        Assert.Single(store.Limiters);

        store.PruneIdleLimiters(ShortWindow, nowMilliseconds: 11_500);
        Assert.Empty(store.Limiters);
    }

    [Fact]
    public void Prune_RemovesLimitersIdleBeyondTwiceTheirWindow()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var store = new PlatformAdminWriteRateLimiter(clock);
        store.Limiters["oid-untouched"] = new TimeProviderFixedWindowRateLimiter(
            new FixedWindowRateLimiterOptions
            {
                PermitLimit = 1,
                Window = ShortWindow,
                QueueLimit = 0,
            },
            clock);
        clock.Advance(TimeSpan.FromSeconds(3.3));

        store.PruneIdleLimiters(ShortWindow, nowMilliseconds: 10_000);

        Assert.Empty(store.Limiters);
    }

    [Fact]
    public void EnforceCap_DropsExcessPartitions()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var store = new PlatformAdminWriteRateLimiter(clock, maxPartitions: 2);
        for (var i = 0; i < 5; i++)
        {
            store.Limiters[$"oid-{i}"] = new TimeProviderFixedWindowRateLimiter(
                new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 1,
                    Window = ShortWindow,
                    QueueLimit = 0,
                },
                clock);
        }

        store.EnforceCap();

        Assert.True(store.Limiters.Count <= 2);
    }

    [Fact]
    public async Task Middleware_AcquireThrows_FailsOpen()
    {
        var nextCalled = false;
        RequestDelegate next = ctx =>
        {
            nextCalled = true;
            ctx.Response.StatusCode = StatusCodes.Status200OK;
            return Task.CompletedTask;
        };

        var middleware = new PlatformAdminWriteRateLimitMiddleware(next);
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/platform-admin/step-up-check";
        context.Request.Method = HttpMethods.Post;
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(PlatformAdminAuthDefaults.ObjectIdClaimType, "oid-test")],
            authenticationType: PlatformAdminAuthDefaults.AuthenticationScheme));

        var options = Options.Create(new PlatformAdminOptions { Enabled = true });
        var monitor = new TestOptionsMonitor(options.Value);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RateLimiting:PlatformAdminWrite:PermitLimit"] = "20",
            ["RateLimiting:PlatformAdminWrite:WindowMinutes"] = "15",
        }).Build();

        await middleware.InvokeAsync(
            context,
            new ThrowingWriteRateLimiter(),
            monitor,
            config,
            NullLogger<PlatformAdminWriteRateLimitMiddleware>.Instance);

        Assert.True(nextCalled);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task Middleware_MissingOid_SkipsLimiterWithoutIpFallback()
    {
        var nextCalled = false;
        var limiter = new RecordingWriteRateLimiter();
        RequestDelegate next = ctx =>
        {
            nextCalled = true;
            ctx.Response.StatusCode = StatusCodes.Status200OK;
            return Task.CompletedTask;
        };

        var middleware = new PlatformAdminWriteRateLimitMiddleware(next);
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/platform-admin/step-up-check";
        context.Request.Method = HttpMethods.Post;
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", "no-oid-here")],
            authenticationType: PlatformAdminAuthDefaults.AuthenticationScheme));

        var monitor = new TestOptionsMonitor(new PlatformAdminOptions { Enabled = true });
        var config = new ConfigurationBuilder().Build();

        await middleware.InvokeAsync(
            context,
            limiter,
            monitor,
            config,
            NullLogger<PlatformAdminWriteRateLimitMiddleware>.Instance);

        Assert.True(nextCalled);
        Assert.Equal(0, limiter.AcquireCalls);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    private static RateLimiter CreateIdleLimiter(FakeTimeProvider clock, TimeSpan window)
    {
        var limiter = new TimeProviderFixedWindowRateLimiter(
            new FixedWindowRateLimiterOptions
            {
                PermitLimit = 1,
                Window = window,
                QueueLimit = 0,
            },
            clock);
        clock.Advance(window * 3 + TimeSpan.FromMilliseconds(100));
        return limiter;
    }

    private sealed class ThrowingWriteRateLimiter : IPlatformAdminWriteRateLimiter
    {
        public ValueTask<RateLimitLease> AcquireAsync(
            string partitionKey,
            int permitLimit,
            TimeSpan window,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException("simulated limiter fault");
    }

    private sealed class RecordingWriteRateLimiter : IPlatformAdminWriteRateLimiter
    {
        public int AcquireCalls { get; private set; }

        public ValueTask<RateLimitLease> AcquireAsync(
            string partitionKey,
            int permitLimit,
            TimeSpan window,
            CancellationToken cancellationToken)
        {
            AcquireCalls++;
            throw new InvalidOperationException("should not acquire");
        }
    }

    private sealed class TestOptionsMonitor(PlatformAdminOptions current) : IOptionsMonitor<PlatformAdminOptions>
    {
        public PlatformAdminOptions CurrentValue { get; } = current;
        public PlatformAdminOptions Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<PlatformAdminOptions, string?> listener) => null;
    }
}
