using System.Collections.Concurrent;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// #1093 S4 / F15 — in-memory per-IP counter for repeated 401s against the admin audience.
/// Process-local (single API instance); alert/log when lockout trips. Not a distributed store.
/// </summary>
public sealed class PlatformAdminAuthFailureTracker
{
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock;

    public PlatformAdminAuthFailureTracker(TimeProvider clock)
    {
        _clock = clock;
    }

    public bool IsLockedOut(string key, PlatformAdminOptions options)
    {
        if (string.IsNullOrEmpty(key) || options.AuthFailureLimit <= 0)
            return false;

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

        var now = _clock.GetUtcNow();
        var window = TimeSpan.FromMinutes(Math.Max(1, options.AuthFailureWindowMinutes));
        var lockout = TimeSpan.FromMinutes(Math.Max(1, options.AuthLockoutMinutes));
        var entry = _entries.GetOrAdd(key, _ => new Entry());

        lock (entry.Gate)
        {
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
                // Successful auth clears the failure streak but does not lift an active lockout early.
                if (entry.LockedUntil is null)
                    entry.Failures.Clear();
            }
        }
    }

    private sealed class Entry
    {
        public object Gate { get; } = new();
        public List<DateTimeOffset> Failures { get; } = [];
        public DateTimeOffset? LockedUntil { get; set; }
    }
}
