using Microsoft.AspNetCore.Http;

namespace ArggonStores.Api.RateLimiting;








public interface IRateLimitPartitionKeyResolver
{
    string Resolve(HttpContext context);
}






public sealed class RemoteIpRateLimitPartitionKeyResolver : IRateLimitPartitionKeyResolver
{
    public string Resolve(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
}
