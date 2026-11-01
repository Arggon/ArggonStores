using ArggonStores.Api.Auth.PlatformAdmin;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.PlatformAdmin;

/// <summary>Architect H3 — idle prune + entry cap on the auth-failure lockout store.</summary>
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
    public void EnforceCap_DropsExcessEntries()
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
}
