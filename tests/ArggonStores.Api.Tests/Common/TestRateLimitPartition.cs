using System.Threading;
using ArggonStores.Api.RateLimiting;
using Microsoft.AspNetCore.Http;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Per-test rate-limit partition ids for classes that share one WebApplicationFactory host
/// across their tests (task-tests-reuse-one-webapplicationfactory-per-test-class). The host's
/// partitioned rate limiters cache one limiter per partition key, and a TestServer has no
/// remote address, so without this every test in the class would draw from the same budget.
/// </summary>
internal static class TestRateLimitPartition
{
    private static int _next;

    public static string Next() => $"test-{Interlocked.Increment(ref _next)}";
}

/// <summary>
/// Test-side <see cref="IRateLimitPartitionKeyResolver"/>: a request that carries the
/// <c>X-Test-Partition</c> header gets that partition; everything else keeps production
/// behavior (resolved remote IP). Test-only because only the test factory registers it.
/// </summary>
internal sealed class TestRateLimitPartitionKeyResolver : IRateLimitPartitionKeyResolver
{
    private readonly RemoteIpRateLimitPartitionKeyResolver _fallback = new();

    public string Resolve(HttpContext context)
    {
        var partition = context.Request.Headers["X-Test-Partition"].ToString();
        return string.IsNullOrEmpty(partition) ? _fallback.Resolve(context) : "test:" + partition;
    }
}
