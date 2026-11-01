using System.Collections.Concurrent;
using System.Threading.RateLimiting;
using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// #1093 S4 / F15 — process-local fixed-window limiters keyed after authentication
/// (Security P2-2: validated principal oid, never an unsigned JWT peek).
/// Bounded by idle prune (2× window) plus a hard partition cap (Architect M1).
/// Cap eviction never removes in-window partitions (<see cref="RateLimiter.IdleDuration"/>
/// null); when the map is full of active entries, new partitions fail closed with a
/// rejected lease (middleware → 429).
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

        // Idle-only prune first so admission sees room left by expired budgets (Architect M1).
        PruneIdleLimiters(window, GateMilliseconds());

        if (Limiters.TryGetValue(partitionKey, out var existing))
            return existing.AcquireAsync(1, cancellationToken);

        // Cap full of non-idle partitions: fail closed for unknown keys — do not insert,
        // do not evict in-window budgets (Architect M1). Middleware maps !IsAcquired → 429.
        if (Limiters.Count >= _maxPartitions)
            return ValueTask.FromResult<RateLimitLease>(new CapRejectedLease(window));

        var created = new TimeProviderFixedWindowRateLimiter(
            new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
            },
            _clock);

        if (!Limiters.TryAdd(partitionKey, created))
        {
            // Lost the insert race — another caller admitted this key; drop the unused instance.
            created.Dispose();
            if (Limiters.TryGetValue(partitionKey, out var winner))
                return winner.AcquireAsync(1, cancellationToken);
            // Winner vanished under prune; fail closed rather than looping.
            return ValueTask.FromResult<RateLimitLease>(new CapRejectedLease(window));
        }

        return created.AcquireAsync(1, cancellationToken);
    }

    private long GateMilliseconds() =>
        (long)_clock.GetElapsedTime(_gateStartTimestamp).TotalMilliseconds;

    /// <summary>
    /// Drops limiters idle for more than twice their window, then enforces
    /// <see cref="MaxPartitions"/> by removing additional idle-only entries.
    /// Never removes in-window partitions. Gated with <see cref="Interlocked"/>
    /// (Architect H4) to at most one sweep per <see cref="PruneMinIntervalMilliseconds"/>.
    /// </summary>
    internal void PruneIdleLimiters(TimeSpan window, long nowMilliseconds)
    {
        while (true)
        {
            var last = Volatile.Read(ref _lastPruneMilliseconds);
            if (nowMilliseconds - last < PruneMinIntervalMilliseconds)
                return;
            if (Interlocked.CompareExchange(ref _lastPruneMilliseconds, nowMilliseconds, last) == last)
                break;
        }

        RemoveIdleBeyondThreshold(window * 2);
        EnforceCap(window);
    }

    /// <summary>
    /// After idle prune, if still over <see cref="MaxPartitions"/>, drop only
    /// entries whose window is not live (<see cref="RateLimiter.IdleDuration"/> not null).
    /// Never removes in-window partitions (Architect M1) — soft overflow is preferred
    /// over resetting an active budget.
    /// </summary>
    internal void EnforceCap(TimeSpan window)
    {
        if (Limiters.Count <= _maxPartitions)
            return;

        // Prefer entries idle beyond 2× window first (same bar as prune).
        var idleThreshold = window * 2;
        foreach (var (key, limiter) in Limiters)
        {
            if (Limiters.Count <= _maxPartitions)
                return;
            if (limiter.IdleDuration is { } idle && idle > idleThreshold)
                Limiters.TryRemove(KeyValuePair.Create(key, limiter));
        }

        // Still over: drop any non-live window (IdleDuration reported) but never IdleDuration null.
        foreach (var (key, limiter) in Limiters)
        {
            if (Limiters.Count <= _maxPartitions)
                return;
            if (limiter.IdleDuration is not null)
                Limiters.TryRemove(KeyValuePair.Create(key, limiter));
        }
        // No third pass — active (IdleDuration null) entries stay; new keys fail closed on Acquire.
    }

    private void RemoveIdleBeyondThreshold(TimeSpan idleThreshold)
    {
        foreach (var (key, limiter) in Limiters)
        {
            if (limiter.IdleDuration is { } idle && idle > idleThreshold)
                Limiters.TryRemove(KeyValuePair.Create(key, limiter));
        }
    }

    /// <summary>Rejected lease when the partition cap refuses a new oid (→ HTTP 429).</summary>
    private sealed class CapRejectedLease(TimeSpan retryAfter) : RateLimitLease
    {
        private static readonly string[] Names = [MetadataName.RetryAfter.Name];

        public override bool IsAcquired => false;

        public override IEnumerable<string> MetadataNames => Names;

        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            if (metadataName == MetadataName.RetryAfter.Name)
            {
                metadata = retryAfter;
                return true;
            }

            metadata = null;
            return false;
        }
    }
}
