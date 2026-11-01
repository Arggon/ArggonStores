using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// #1093 S4 / F15 — post-auth write budget for PlatformAdmin state-changing routes.
/// Must run after <c>UseAuthorization</c> so the partition key is the validated oid (P2-2).
/// </summary>
public sealed class PlatformAdminWriteRateLimitMiddleware
{
    private readonly RequestDelegate _next;

    public PlatformAdminWriteRateLimitMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(
        HttpContext context,
        PlatformAdminWriteRateLimiter limiter,
        IOptionsMonitor<PlatformAdminOptions> optionsMonitor,
        IConfiguration configuration,
        ILogger<PlatformAdminWriteRateLimitMiddleware> logger)
    {
        var options = optionsMonitor.CurrentValue;
        var path = context.Request.Path;
        var isAdminRoute = path.StartsWithSegments(
            PlatformAdminAuthDefaults.RoutePrefix,
            StringComparison.OrdinalIgnoreCase);

        if (!isAdminRoute || !options.Enabled)
        {
            await _next(context);
            return;
        }

        var method = context.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
        {
            await _next(context);
            return;
        }

        // Authorization already ran; only authenticated admin writes are budgeted by oid.
        if (context.User.Identity?.IsAuthenticated != true)
        {
            await _next(context);
            return;
        }

        var oid = context.User.FindFirstValue(PlatformAdminAuthDefaults.ObjectIdClaimType)
            ?? context.User.FindFirstValue(PlatformAdminAuthDefaults.ObjectIdClaimTypeMapped);
        var partition = !string.IsNullOrWhiteSpace(oid)
            ? "oid:" + oid
            : "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");

        var section = configuration.GetSection("RateLimiting:PlatformAdminWrite");
        var permitLimit = section.GetValue("PermitLimit", 20);
        if (permitLimit <= 0)
            permitLimit = 20;
        var windowMinutes = section.GetValue("WindowMinutes", 15);
        var windowSeconds = section.GetValue("WindowSeconds", 0);
        var window = windowSeconds > 0
            ? TimeSpan.FromSeconds(windowSeconds)
            : TimeSpan.FromMinutes(windowMinutes > 0 ? windowMinutes : 15);

        using var lease = await limiter.AcquireAsync(
            "pa-write:" + partition,
            permitLimit,
            window,
            context.RequestAborted);

        if (!lease.IsAcquired)
        {
            logger.LogInformation(
                "PlatformAdmin write rejected by rate limit (path={Path}, partition={Partition}).",
                path.Value,
                partition.StartsWith("oid:", StringComparison.Ordinal) ? "oid" : partition);
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            var retryAfterSeconds = (int)Math.Max(1, window.TotalSeconds);
            if (lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                retryAfterSeconds = (int)Math.Max(1, retryAfter.TotalSeconds);
            context.Response.Headers.RetryAfter = retryAfterSeconds.ToString();
            return;
        }

        await _next(context);
    }
}
