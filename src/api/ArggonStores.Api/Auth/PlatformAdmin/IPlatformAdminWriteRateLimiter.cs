using System.Threading.RateLimiting;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>#1093 S4 / F15 — post-auth write budget acquire (oid-partitioned).</summary>
public interface IPlatformAdminWriteRateLimiter
{
    ValueTask<RateLimitLease> AcquireAsync(
        string partitionKey,
        int permitLimit,
        TimeSpan window,
        CancellationToken cancellationToken);
}
