using System.Security.Claims;
using ArggonStores.Api.Auth.PlatformAdmin;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.PlatformAdmin;

/// <summary>Architect H3/H4 + Security H3 — idle prune, fail-closed cap, never evict active lockouts.</summary>
public class PlatformAdminAuthFailureTrackerTests
{
    private static PlatformAdminOptions Options(int windowMinutes = 1, int lockoutMinutes = 1) => new()
    {
        Enabled = true,
        AuthFailureLimit = 3,
        AuthFailureWindowMinutes = windowMinutes,
        AuthLockoutMinutes = lockoutMinutes,
    };

    [Fact]
    public void Prune_RemovesIdleUnlockedEntries()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var tracker = new PlatformAdminAuthFailureTracker(clock);
        var options = Options();

        tracker.RecordFailure("ip:1.1.1.1", options);
        Assert.Single(tracker.Entries);

        // Idle beyond 2× max(window, lockout) minutes.
        clock.Advance(TimeSpan.FromMinutes(3));
        tracker.PruneIdleEntries(options, nowMilliseconds: 10_000);

        Assert.Empty(tracker.Entries);
    }

    [Fact]
    public void Prune_IsGatedToOncePerInterval()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var tracker = new PlatformAdminAuthFailureTracker(clock);
        var options = Options();

        tracker.PruneIdleEntries(options, nowMilliseconds: 10_000);

        tracker.Entries["ip:stale"] = new PlatformAdminAuthFailureTracker.Entry
        {
            LastActivityUtc = clock.GetUtcNow().AddMinutes(-10),
        };
        tracker.PruneIdleEntries(options, nowMilliseconds: 10_500);
        Assert.Single(tracker.Entries);

        tracker.PruneIdleEntries(options, nowMilliseconds: 11_500);
        Assert.Empty(tracker.Entries);
    }

    [Fact]
    public void Prune_KeepsActiveLockout()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var tracker = new PlatformAdminAuthFailureTracker(clock);
        var options = Options(windowMinutes: 15, lockoutMinutes: 15);

        for (var i = 0; i < 3; i++)
            tracker.RecordFailure("ip:locked", options);

        Assert.True(tracker.IsLockedOut("ip:locked", options));

        clock.Advance(TimeSpan.FromMinutes(1));
        tracker.PruneIdleEntries(options, nowMilliseconds: 10_000);

        Assert.True(tracker.Entries.ContainsKey("ip:locked"));
        Assert.True(tracker.IsLockedOut("ip:locked", options));
    }

    [Fact]
    public void EnforceCap_DropsUnlockedEntries_NeverActiveLockouts()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var tracker = new PlatformAdminAuthFailureTracker(clock, maxEntries: 2);
        var now = clock.GetUtcNow();
        for (var i = 0; i < 5; i++)
        {
            tracker.Entries[$"ip:{i}"] = new PlatformAdminAuthFailureTracker.Entry
            {
                LastActivityUtc = now,
            };
        }

        tracker.EnforceCap(now);

        Assert.True(tracker.Entries.Count <= 2);
    }

    [Fact]
    public void CapFullOfActiveLockouts_SurvivesPressure_NewIpTreatedAsLocked()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var tracker = new PlatformAdminAuthFailureTracker(clock, maxEntries: 2);
        var options = Options(windowMinutes: 15, lockoutMinutes: 15);
        var now = clock.GetUtcNow();

        tracker.Entries["ip:locked-a"] = new PlatformAdminAuthFailureTracker.Entry
        {
            LastActivityUtc = now,
            LockedUntil = now.AddMinutes(15),
        };
        tracker.Entries["ip:locked-b"] = new PlatformAdminAuthFailureTracker.Entry
        {
            LastActivityUtc = now,
            LockedUntil = now.AddMinutes(15),
        };

        tracker.EnforceCap(now);
        Assert.Equal(2, tracker.Entries.Count);
        Assert.True(tracker.IsLockedOut("ip:locked-a", options));
        Assert.True(tracker.IsLockedOut("ip:locked-b", options));

        // Unknown IP under active-full cap: fail closed (Security H3 / Architect H3).
        Assert.True(tracker.IsLockedOut("ip:new-attacker", options));

        // Recording a failure must not shed existing lockouts or invent a silent no-op admit.
        tracker.RecordFailure("ip:new-attacker", options);
        Assert.Equal(2, tracker.Entries.Count);
        Assert.False(tracker.Entries.ContainsKey("ip:new-attacker"));
        Assert.True(tracker.IsLockedOut("ip:locked-a", options));
        Assert.True(tracker.IsLockedOut("ip:locked-b", options));
    }

    [Fact]
    public async Task CapFullOfActiveLockouts_ValidTokenStillPassesMiddleware()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var tracker = new PlatformAdminAuthFailureTracker(clock, maxEntries: 2);
        var now = clock.GetUtcNow();
        tracker.Entries["ip:locked-a"] = new PlatformAdminAuthFailureTracker.Entry
        {
            LastActivityUtc = now,
            LockedUntil = now.AddMinutes(15),
        };
        tracker.Entries["ip:locked-b"] = new PlatformAdminAuthFailureTracker.Entry
        {
            LastActivityUtc = now,
            LockedUntil = now.AddMinutes(15),
        };

        var nextCalled = false;
        RequestDelegate next = ctx =>
        {
            nextCalled = true;
            ctx.Response.StatusCode = StatusCodes.Status200OK;
            return Task.CompletedTask;
        };

        var middleware = new PlatformAdminAuthLockoutMiddleware(next);
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/platform-admin/ping";
        context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("9.9.9.9");

        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(PlatformAdminAuthDefaults.ObjectIdClaimType, "oid-ok")],
            authenticationType: PlatformAdminAuthDefaults.AuthenticationScheme));
        var services = new ServiceCollection();
        services.AddSingleton<IAuthenticationService>(new StubAuthService(AuthenticateResult.Success(
            new AuthenticationTicket(principal, PlatformAdminAuthDefaults.AuthenticationScheme))));
        context.RequestServices = services.BuildServiceProvider();

        var monitor = new TestOptionsMonitor(Options(windowMinutes: 15, lockoutMinutes: 15));

        await middleware.InvokeAsync(
            context,
            tracker,
            monitor,
            NullLogger<PlatformAdminAuthLockoutMiddleware>.Instance);

        Assert.True(nextCalled);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        // Active lockouts untouched; valid token never consulted IsLockedOut for blocking.
        Assert.Equal(2, tracker.Entries.Count);
        Assert.True(tracker.Entries.ContainsKey("ip:locked-a"));
        Assert.True(tracker.Entries.ContainsKey("ip:locked-b"));
    }

    [Fact]
    public async Task CapFullOfActiveLockouts_UnauthenticatedNewIp_Returns429()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var tracker = new PlatformAdminAuthFailureTracker(clock, maxEntries: 2);
        var now = clock.GetUtcNow();
        tracker.Entries["ip:locked-a"] = new PlatformAdminAuthFailureTracker.Entry
        {
            LastActivityUtc = now,
            LockedUntil = now.AddMinutes(15),
        };
        tracker.Entries["ip:locked-b"] = new PlatformAdminAuthFailureTracker.Entry
        {
            LastActivityUtc = now,
            LockedUntil = now.AddMinutes(15),
        };

        var nextCalled = false;
        RequestDelegate next = _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        };

        var middleware = new PlatformAdminAuthLockoutMiddleware(next);
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/platform-admin/ping";
        context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("8.8.8.8");

        var services = new ServiceCollection();
        services.AddSingleton<IAuthenticationService>(new StubAuthService(AuthenticateResult.Fail("nope")));
        context.RequestServices = services.BuildServiceProvider();

        var monitor = new TestOptionsMonitor(Options(windowMinutes: 15, lockoutMinutes: 15));

        await middleware.InvokeAsync(
            context,
            tracker,
            monitor,
            NullLogger<PlatformAdminAuthLockoutMiddleware>.Instance);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status429TooManyRequests, context.Response.StatusCode);
        Assert.Equal(2, tracker.Entries.Count);
    }

    private sealed class StubAuthService(AuthenticateResult result) : IAuthenticationService
    {
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
            Task.FromResult(result);

        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            Task.CompletedTask;

        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            Task.CompletedTask;

        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties) =>
            Task.CompletedTask;

        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            Task.CompletedTask;
    }

    private sealed class TestOptionsMonitor(PlatformAdminOptions current) : IOptionsMonitor<PlatformAdminOptions>
    {
        public PlatformAdminOptions CurrentValue { get; } = current;
        public PlatformAdminOptions Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<PlatformAdminOptions, string?> listener) => null;
    }
}
