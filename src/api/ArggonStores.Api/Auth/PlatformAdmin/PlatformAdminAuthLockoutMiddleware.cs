using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Auth.PlatformAdmin;

/// <summary>
/// #1093 S4 / F15 — lockout on repeated 401 against the admin audience (per remote IP).
/// Runs after authentication so status codes reflect real auth outcomes.
/// Security P2-3 — a validated PlatformAdmin token is never blocked by IP lockout;
/// only real authentication failures increment the counter.
/// </summary>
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

        // Authenticate the admin scheme first so a valid token never hits lockout (P2-3).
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

        // Count only real authentication failures (401 after the pipeline), never 403/step-up.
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
