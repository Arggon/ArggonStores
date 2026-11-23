using System.Threading.RateLimiting;

namespace ArggonStores.Api.Auth.PlatformAdmin;


public interface IPlatformAdminWriteRateLimiter
{
    ValueTask<RateLimitLease> AcquireAsync(
        string partitionKey,
        int permitLimit,
        TimeSpan window,
        CancellationToken cancellationToken);
}
