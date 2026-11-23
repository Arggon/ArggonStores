using System.Diagnostics.Metrics;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Auth.PlatformAdmin;









public sealed class PlatformAdminWriteRateLimitMiddleware
{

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


        if (context.User.Identity?.IsAuthenticated != true)
        {
            await _next(context);
            return;
        }

        var oid = context.User.FindFirstValue(PlatformAdminAuthDefaults.ObjectIdClaimType)
            ?? context.User.FindFirstValue(PlatformAdminAuthDefaults.ObjectIdClaimTypeMapped);
        if (string.IsNullOrWhiteSpace(oid))
        {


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
