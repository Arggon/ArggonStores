using System.Collections.Concurrent;
using System.Threading.RateLimiting;
using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// #1093 S4 / F15 — process-local fixed-window limiters keyed after authentication
/// (Security P2-2: validated principal oid, never an unsigned JWT peek).
/// Bounded by idle prune (2× window) plus a hard partition cap (Architect M1),
/// matching <see cref="ArggonStores.Api.RateLimiting.StorefrontPaymentPreferenceLimiterStore"/>.
/// </summary>
public sealed class PlatformAdminWriteRateLimiter : IPlatformAdminWriteRateLimiter
{
    /// <summary>Minimum delay between full prune sweeps (same gate as storefront limiter store).</summary>
    internal const int PruneMinIntervalMilliseconds = 1_000;

    /// <summary>Hard cap on retained oid partitions after idle prune (Architect M1).</summary>
    internal const int MaxPartitions = 1_024;

    private readonly TimeProvider _clock;
    private readonly int _maxPartitions;
    private readonly long _gateStartTimestamp;
    private long _lastPruneMilliseconds;

    public PlatformAdminWriteRateLimiter(TimeProvider clock, int? maxPartitions = null)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
        _maxPartitions = maxPartitions is > 0 ? maxPartitions.Value : MaxPartitions;
        _gateStartTimestamp = clock.GetTimestamp();
    }

    // Internal for tests (InternalsVisibleTo ArggonStores.Tests).
    internal ConcurrentDictionary<string, RateLimiter> Limiters { get; } = new(StringComparer.Ordinal);

    public ValueTask<RateLimitLease> AcquireAsync(
        string partitionKey,
        int permitLimit,
        TimeSpan window,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partitionKey);
        if (window <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(window));

        var limiter = Limiters.GetOrAdd(
            partitionKey,
            static (_, state) => new TimeProviderFixedWindowRateLimiter(
                new FixedWindowRateLimiterOptions
                {
                    PermitLimit = state.PermitLimit,
                    Window = state.Window,
                    QueueLimit = 0,
                },
                state.Clock),
            (PermitLimit: permitLimit, Window: window, Clock: _clock));

        PruneIdleLimiters(window, GateMilliseconds());

        return limiter.AcquireAsync(1, cancellationToken);
    }

    private long GateMilliseconds() =>
        (long)_clock.GetElapsedTime(_gateStartTimestamp).TotalMilliseconds;

    /// <summary>
    /// Drops limiters idle for more than twice their window, then enforces
    /// <see cref="MaxPartitions"/>. Gated to at most one sweep per
    /// <see cref="PruneMinIntervalMilliseconds"/>.
    /// </summary>
    internal void PruneIdleLimiters(TimeSpan window, long nowMilliseconds)
    {
        if (nowMilliseconds - _lastPruneMilliseconds < PruneMinIntervalMilliseconds)
            return;

        _lastPruneMilliseconds = nowMilliseconds;

        var idleThreshold = window * 2;
        foreach (var (key, limiter) in Limiters)
        {
            if (limiter.IdleDuration is { } idle && idle > idleThreshold)
                Limiters.TryRemove(KeyValuePair.Create(key, limiter));
        }

        EnforceCap();
    }

    /// <summary>
    /// After idle prune, if the map is still over <see cref="MaxPartitions"/>,
    /// drop additional idle entries first, then arbitrary excess (race-safe TryRemove).
    /// </summary>
    internal void EnforceCap()
    {
        if (Limiters.Count <= _maxPartitions)
            return;

        foreach (var (key, limiter) in Limiters)
        {
            if (Limiters.Count <= _maxPartitions)
                return;
            // Prefer entries that report any idle duration (window expired / never acquired).
            if (limiter.IdleDuration is not null)
                Limiters.TryRemove(KeyValuePair.Create(key, limiter));
        }

        foreach (var (key, limiter) in Limiters)
        {
            if (Limiters.Count <= _maxPartitions)
                return;
            Limiters.TryRemove(KeyValuePair.Create(key, limiter));
        }
    }
}
