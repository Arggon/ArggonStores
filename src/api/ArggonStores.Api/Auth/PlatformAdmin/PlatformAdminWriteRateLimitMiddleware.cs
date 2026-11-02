using System.Diagnostics.Metrics;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// #1093 S4 / F15 — post-auth write budget for PlatformAdmin state-changing routes.
/// Must run after <c>UseAuthorization</c> so the partition key is the validated oid (P2-2).
/// Partition is oid-only (Architect H2); missing oid on a write fails closed with 403
/// (Reviewer M1 / Architect H2) — never skip the budget.
/// Unexpected <c>AcquireAsync</c> faults fail open (Architect H1): log + metric + continue,
/// never 500 the write surface.
/// </summary>
public sealed class PlatformAdminWriteRateLimitMiddleware
{
    /// <summary>Meter name for PlatformAdmin write-limiter instrumentation.</summary>
    public const string MeterName = "ArggonStores.PlatformAdmin.WriteRateLimit";

    private static readonly Meter Meter = new(MeterName, "1.0.0");
    private static readonly Counter<long> FailOpenCounter =
        Meter.CreateCounter<long>("pa.write_limiter.fail_open");

    private readonly RequestDelegate _next;

    public PlatformAdminWriteRateLimitMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(
        HttpContext context,
        IPlatformAdminWriteRateLimiter limiter,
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
        if (string.IsNullOrWhiteSpace(oid))
        {
            // Reviewer M1 / Architect H2 — fail closed: authenticated write without oid
            // must not bypass the budget (step-up-check and catalog writes alike).
            logger.LogWarning(
                "PlatformAdmin write rejected: authenticated principal missing oid (path={Path}).",
                path.Value);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        var partition = "oid:" + oid;

        var section = configuration.GetSection("RateLimiting:PlatformAdminWrite");
        var permitLimit = section.GetValue("PermitLimit", 20);
        if (permitLimit <= 0)
            permitLimit = 20;
        var windowMinutes = section.GetValue("WindowMinutes", 15);
        var windowSeconds = section.GetValue("WindowSeconds", 0);
        var window = windowSeconds > 0
            ? TimeSpan.FromSeconds(windowSeconds)
            : TimeSpan.FromMinutes(windowMinutes > 0 ? windowMinutes : 15);

        RateLimitLease? lease = null;
        try
        {
            lease = await limiter.AcquireAsync(
                "pa-write:" + partition,
                permitLimit,
                window,
                context.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Architect H1 — explicit fail-open: limiter infrastructure faults must not 500
            // the admin write surface. Prefer allowing the write (authz already passed) over
            // turning a process-local store glitch into an outage for stewards.
            FailOpenCounter.Add(1);
            logger.LogWarning(
                ex,
                "PlatformAdmin write rate limiter failed open after AcquireAsync fault (path={Path}).",
                path.Value);
            await _next(context);
            return;
        }

        using (lease)
        {
            if (!lease.IsAcquired)
            {
                logger.LogInformation(
                    "PlatformAdmin write rejected by rate limit (path={Path}, partition=oid).",
                    path.Value);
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
}
