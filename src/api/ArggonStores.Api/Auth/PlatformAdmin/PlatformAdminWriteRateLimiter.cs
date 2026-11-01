using System.Collections.Concurrent;
using System.Threading.RateLimiting;
using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// #1093 S4 / F15 — process-local fixed-window limiters keyed after authentication
/// (Security P2-2: validated principal oid, never an unsigned JWT peek).
/// </summary>
public sealed class PlatformAdminWriteRateLimiter
{
    private readonly ConcurrentDictionary<string, RateLimiter> _limiters = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock;

    public PlatformAdminWriteRateLimiter(TimeProvider clock)
    {
        _clock = clock;
    }

    public ValueTask<RateLimitLease> AcquireAsync(
        string partitionKey,
        int permitLimit,
        TimeSpan window,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partitionKey);
        var limiter = _limiters.GetOrAdd(
            partitionKey,
            _ => new TimeProviderFixedWindowRateLimiter(
                new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = window,
                    QueueLimit = 0,
                },
                _clock));
        return limiter.AcquireAsync(1, cancellationToken);
    }
}
