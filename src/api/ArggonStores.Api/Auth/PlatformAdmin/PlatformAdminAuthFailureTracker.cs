using System.Collections.Concurrent;

namespace ArggonStores.Api.Auth.PlatformAdmin;









public sealed class PlatformAdminAuthFailureTracker
{

    internal const int PruneMinIntervalMilliseconds = 1_000;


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


    internal ConcurrentDictionary<string, Entry> Entries => _entries;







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

                entry.Failures.Clear();
                entry.LockedUntil = null;
                entry.LastActivityUtc = _clock.GetUtcNow();
            }
        }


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


                if (entry.LockedUntil is not { } until || until <= now)
                    return false;
            }
        }

        return true;
    }

    private long GateMilliseconds() =>
        (long)_clock.GetElapsedTime(_gateStartTimestamp).TotalMilliseconds;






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






    internal void EnforceCap(DateTimeOffset now, TimeSpan? idleThreshold = null)
    {
        if (_entries.Count <= _maxEntries)
            return;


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
