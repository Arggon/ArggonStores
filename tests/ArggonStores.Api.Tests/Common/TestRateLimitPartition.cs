using System.Threading;
using ArggonStores.Api.RateLimiting;
using Microsoft.AspNetCore.Http;

namespace ArggonStores.Tests.Common;







internal static class TestRateLimitPartition
{
    private static int _next;

    public static string Next() => $"test-{Interlocked.Increment(ref _next)}";
}






internal sealed class TestRateLimitPartitionKeyResolver : IRateLimitPartitionKeyResolver
{
    private readonly RemoteIpRateLimitPartitionKeyResolver _fallback = new();

    public string Resolve(HttpContext context)
    {
        var partition = context.Request.Headers["X-Test-Partition"].ToString();
        return string.IsNullOrEmpty(partition) ? _fallback.Resolve(context) : "test:" + partition;
    }
}
