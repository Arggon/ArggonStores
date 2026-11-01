using ArggonStores.Api.Auth.PlatformAdmin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Api.Controllers;

/// <summary>
/// #1093 S1/S3 stub admin surface. No catalog writes yet (those land in S4).
/// F14 — Bearer-only (no cookie session). F18 — <see cref="PlatformAdminAuthDefaults.PolicyName"/>.
/// F5 / S3 — <see cref="PlatformAdminAuthDefaults.RequireRecentStepUpPolicyName"/> on every admin route
/// (default until a future slice loosens reads).
/// F19 — hidden with 404 while <c>PlatformAdmin:Enabled</c> is false (middleware gate).
/// </summary>
[ApiController]
[Route("api/platform-admin")]
[Authorize(Policy = PlatformAdminAuthDefaults.PolicyName)]
[Authorize(Policy = PlatformAdminAuthDefaults.RequireRecentStepUpPolicyName)]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
public sealed class PlatformAdminController : ControllerBase
{
    /// <summary>
    /// Authenticated ping so A1–A9 can exercise the scheme + policy + step-up without a write.
    /// </summary>
    [HttpGet("ping")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult Ping()
    {
        // Never echo claims or tokens.
        return Ok(new { status = "ok", surface = "platform-admin", slice = "1093-s3" });
    }

    /// <summary>
    /// Stub write so A5 can exercise RequireRecentStepUp on a state-changing verb before S4.
    /// No catalog mutation — body is ignored; response is acknowledgment only.
    /// </summary>
    [HttpPost("step-up-check")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult StepUpCheck()
    {
        return Ok(new { status = "ok", surface = "platform-admin", gate = "RequireRecentStepUp" });
    }
}
