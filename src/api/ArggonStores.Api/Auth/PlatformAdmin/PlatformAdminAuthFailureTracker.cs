using System.Collections.Concurrent;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// #1093 S4 / F15 — in-memory per-IP counter for repeated 401s against the admin audience.
/// Process-local (single API instance); alert/log when lockout trips. Not a distributed store.
/// Bounded by idle prune + hard cap (Architect H3 / M1 pattern).
/// </summary>
public sealed class PlatformAdminAuthFailureTracker
{
    /// <summary>Minimum delay between full prune sweeps.</summary>
    internal const int PruneMinIntervalMilliseconds = 1_000;

    /// <summary>Hard cap on retained IP partitions after idle prune (Architect H3).</summary>
    internal const int MaxEntries = 4_096;

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock;
    private readonly int _maxEntries;
    private readonly long _gateStartTimestamp;
    private long _lastPruneMilliseconds;

    public PlatformAdminAuthFailureTracker(TimeProvider clock, int? maxEntries = null)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
        _maxEntries = maxEntries is > 0 ? maxEntries.Value : MaxEntries;
        _gateStartTimestamp = clock.GetTimestamp();
    }

    // Internal for tests.
    internal ConcurrentDictionary<string, Entry> Entries => _entries;

    public bool IsLockedOut(string key, PlatformAdminOptions options)
    {
        if (string.IsNullOrEmpty(key) || options.AuthFailureLimit <= 0)
            return false;

        MaybePrune(options);

        if (!_entries.TryGetValue(key, out var entry))
            return false;

        var now = _clock.GetUtcNow();
        lock (entry.Gate)
        {
            if (entry.LockedUntil is { } until && until > now)
                return true;
            if (entry.LockedUntil is { } stale && stale <= now)
            {
                entry.LockedUntil = null;
                entry.Failures.Clear();
            }
            return false;
        }
    }

    public void RecordFailure(string key, PlatformAdminOptions options, ILogger? logger = null)
    {
        if (string.IsNullOrEmpty(key) || options.AuthFailureLimit <= 0)
            return;

        MaybePrune(options);

        var now = _clock.GetUtcNow();
        var window = TimeSpan.FromMinutes(Math.Max(1, options.AuthFailureWindowMinutes));
        var lockout = TimeSpan.FromMinutes(Math.Max(1, options.AuthLockoutMinutes));
        var entry = _entries.GetOrAdd(key, _ => new Entry { LastActivityUtc = now });

        lock (entry.Gate)
        {
            entry.LastActivityUtc = now;
            if (entry.LockedUntil is { } until && until > now)
                return;

            entry.Failures.RemoveAll(t => now - t > window);
            entry.Failures.Add(now);
            if (entry.Failures.Count >= options.AuthFailureLimit)
            {
                entry.LockedUntil = now.Add(lockout);
                entry.Failures.Clear();
                logger?.LogWarning(
                    "PlatformAdmin auth lockout tripped for partition {Partition} until {LockedUntilUtc} (limit={Limit}/{WindowMinutes}m).",
                    key,
                    entry.LockedUntil.Value.UtcDateTime,
                    options.AuthFailureLimit,
                    options.AuthFailureWindowMinutes);
            }
        }
    }

    public void RecordSuccess(string key)
    {
        if (string.IsNullOrEmpty(key))
            return;
        if (_entries.TryGetValue(key, out var entry))
        {
            lock (entry.Gate)
            {
                // Valid PlatformAdmin auth clears failures and lifts IP lockout (Security P2-3).
                entry.Failures.Clear();
                entry.LockedUntil = null;
                entry.LastActivityUtc = _clock.GetUtcNow();
            }
        }
    }

    private long GateMilliseconds() =>
        (long)_clock.GetElapsedTime(_gateStartTimestamp).TotalMilliseconds;

    /// <summary>
    /// Drops idle unlocked entries (no active lockout, last activity older than
    /// 2× max(failure window, lockout)), then enforces <see cref="MaxEntries"/>.
    /// </summary>
    internal void PruneIdleEntries(PlatformAdminOptions options, long nowMilliseconds)
    {
        if (nowMilliseconds - _lastPruneMilliseconds < PruneMinIntervalMilliseconds)
            return;

        _lastPruneMilliseconds = nowMilliseconds;

        var now = _clock.GetUtcNow();
        var windowMinutes = Math.Max(1, Math.Max(options.AuthFailureWindowMinutes, options.AuthLockoutMinutes));
        var idleThreshold = TimeSpan.FromMinutes(windowMinutes * 2);

        foreach (var (key, entry) in _entries)
        {
            lock (entry.Gate)
            {
                if (entry.LockedUntil is { } until && until > now)
                    continue;
                if (now - entry.LastActivityUtc <= idleThreshold)
                    continue;
            }

            _entries.TryRemove(KeyValuePair.Create(key, entry));
        }

        EnforceCap(now);
    }

    internal void EnforceCap(DateTimeOffset now)
    {
        if (_entries.Count <= _maxEntries)
            return;

        foreach (var (key, entry) in _entries)
        {
            if (_entries.Count <= _maxEntries)
                return;
            lock (entry.Gate)
            {
                if (entry.LockedUntil is { } until && until > now)
                    continue;
            }

            _entries.TryRemove(KeyValuePair.Create(key, entry));
        }

        foreach (var (key, entry) in _entries)
        {
            if (_entries.Count <= _maxEntries)
                return;
            _entries.TryRemove(KeyValuePair.Create(key, entry));
        }
    }

    private void MaybePrune(PlatformAdminOptions options) =>
        PruneIdleEntries(options, GateMilliseconds());

    internal sealed class Entry
    {
        public object Gate { get; } = new();
        public List<DateTimeOffset> Failures { get; } = [];
        public DateTimeOffset? LockedUntil { get; set; }
        public DateTimeOffset LastActivityUtc { get; set; }
    }
}
