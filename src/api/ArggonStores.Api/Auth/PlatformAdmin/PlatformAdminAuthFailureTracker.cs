using System.Collections.Concurrent;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// #1093 S4 / F15 — in-memory per-IP counter for repeated 401s against the admin audience.
/// Process-local (single API instance); alert/log when lockout trips. Not a distributed store.
/// Bounded by idle prune + hard cap (Architect H3 / M1 pattern).
/// Cap eviction never removes entries with <c>LockedUntil &gt; now</c> (Security H3 /
/// Architect H3). When the map is full of active lockouts, unknown IPs that fail auth
/// are treated as locked (429) — valid tokens still authenticate first and are never blocked.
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

    /// <summary>
    /// True when the key is under an active lockout, or when the cap is full of
    /// non-evictable active lockouts and this key is not yet tracked (Security H3
    /// fail-closed admission: new IPs that fail auth are treated as locked — not
    /// simply dropped from tracking).
    /// </summary>
    public bool IsLockedOut(string key, PlatformAdminOptions options)
    {
        if (string.IsNullOrEmpty(key) || options.AuthFailureLimit <= 0)
            return false;

        MaybePrune(options);

        if (_entries.TryGetValue(key, out var entry))
        {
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

        // Cap full and this IP is unknown: fail closed for unauthenticated traffic
        // (Security H3 / Architect H3). Middleware still authenticates valid tokens first.
        return CapBlocksNewKeys();
    }

    public void RecordFailure(string key, PlatformAdminOptions options, ILogger? logger = null)
    {
        if (string.IsNullOrEmpty(key) || options.AuthFailureLimit <= 0)
            return;

        MaybePrune(options);

        var now = _clock.GetUtcNow();
        var window = TimeSpan.FromMinutes(Math.Max(1, options.AuthFailureWindowMinutes));
        var lockout = TimeSpan.FromMinutes(Math.Max(1, options.AuthLockoutMinutes));

        if (!_entries.ContainsKey(key))
        {
            // Do not silently drop tracking: if we cannot admit a new key under an
            // active-full cap, leave the map alone — IsLockedOut already treats the
            // unknown IP as locked (Security H3: "Don't simply stop tracking new IPs"
            // means fail closed via lockout semantics, not ignore).
            if (CapBlocksNewKeys())
                return;

            _entries.TryAdd(key, new Entry { LastActivityUtc = now });
        }

        if (!_entries.TryGetValue(key, out var entry))
            return;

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
        // Unknown key under a full active-lockout cap: success path does not need an
        // entry — middleware already let a validated token through before IsLockedOut.
    }

    private bool CapBlocksNewKeys()
    {
        if (_entries.Count < _maxEntries)
            return false;

        var now = _clock.GetUtcNow();
        foreach (var entry in _entries.Values)
        {
            lock (entry.Gate)
            {
                // Any unlocked (or expired-lockout) slot means we are not "full of
                // active lockouts" — EnforceCap / prune can reclaim; do not block.
                if (entry.LockedUntil is not { } until || until <= now)
                    return false;
            }
        }

        return true;
    }

    private long GateMilliseconds() =>
        (long)_clock.GetElapsedTime(_gateStartTimestamp).TotalMilliseconds;

    /// <summary>
    /// Drops idle unlocked entries (no active lockout, last activity older than
    /// 2× max(failure window, lockout)), then enforces <see cref="MaxEntries"/>
    /// without ever removing <c>LockedUntil &gt; now</c> (Security H3).
    /// </summary>
    internal void PruneIdleEntries(PlatformAdminOptions options, long nowMilliseconds)
    {
        while (true)
        {
            var last = Volatile.Read(ref _lastPruneMilliseconds);
            if (nowMilliseconds - last < PruneMinIntervalMilliseconds)
                return;
            if (Interlocked.CompareExchange(ref _lastPruneMilliseconds, nowMilliseconds, last) == last)
                break;
        }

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

        EnforceCap(now, idleThreshold);
    }

    /// <summary>
    /// Evict unlocked (and expired-lockout) entries only — never
    /// <c>LockedUntil &gt; now</c> (Security H3 / Architect H3). Prefers idle /
    /// expired before other unlocked victims (Reviewer cheap).
    /// </summary>
    internal void EnforceCap(DateTimeOffset now, TimeSpan? idleThreshold = null)
    {
        if (_entries.Count <= _maxEntries)
            return;

        // Pass 1: unlocked + idle/expired (prefer reclaiming cold entries).
        if (idleThreshold is { } threshold)
        {
            foreach (var (key, entry) in _entries)
            {
                if (_entries.Count <= _maxEntries)
                    return;
                lock (entry.Gate)
                {
                    if (entry.LockedUntil is { } until && until > now)
                        continue;
                    if (now - entry.LastActivityUtc <= threshold)
                        continue;
                }

                _entries.TryRemove(KeyValuePair.Create(key, entry));
            }
        }

        // Pass 2: any remaining unlocked / expired-lockout entries.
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

        // No third pass — active lockouts stay. Soft overflow until one expires;
        // CapBlocksNewKeys fail-closes unknown IPs while full of actives.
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
