using Microsoft.AspNetCore.Http;

namespace ArggonStores.Api.RateLimiting;

/// <summary>
/// Resolves the partition key used by the app rate limiting policies. Production behavior is
/// the resolved client IP (the Forwarded Headers middleware maps trusted proxies into
/// <see cref="HttpContext.Connection"/>); tests replace it through DI so each test can claim
/// its own partition when a class shares one WebApplicationFactory host across tests
/// (task-tests-reuse-one-webapplicationfactory-per-test-class).
/// </summary>
public interface IRateLimitPartitionKeyResolver
{
    string Resolve(HttpContext context);
}

/// <summary>
/// Production partition key: the resolved remote address (empty when there is none, exactly as
/// the inline implementation always did). Never reads untrusted headers — spoofing a partition
/// is the thing this indirection must not enable outside tests.
/// </summary>
public sealed class RemoteIpRateLimitPartitionKeyResolver : IRateLimitPartitionKeyResolver
{
    public string Resolve(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
}
