using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Auth.PlatformAdmin;







public sealed class PlatformAdminAuthLockoutMiddleware
{
    private readonly RequestDelegate _next;

    public PlatformAdminAuthLockoutMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(
        HttpContext context,
        PlatformAdminAuthFailureTracker tracker,
        IOptionsMonitor<PlatformAdminOptions> optionsMonitor,
        ILogger<PlatformAdminAuthLockoutMiddleware> logger)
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

        var key = "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");


        var auth = await context.AuthenticateAsync(PlatformAdminAuthDefaults.AuthenticationScheme);
        if (auth.Succeeded)
        {
            tracker.RecordSuccess(key);
            await _next(context);
            return;
        }

        if (tracker.IsLockedOut(key, options))
        {
            logger.LogInformation("PlatformAdmin request rejected by auth lockout (path={Path}).", path.Value);
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers.RetryAfter = Math.Max(1, options.AuthLockoutMinutes * 60).ToString();
            return;
        }

        await _next(context);


        if (context.Response.StatusCode == StatusCodes.Status401Unauthorized)
        {
            tracker.RecordFailure(key, options, logger);
        }
        else if (context.Response.StatusCode is >= 200 and < 300)
        {
            tracker.RecordSuccess(key);
        }
    }
}
