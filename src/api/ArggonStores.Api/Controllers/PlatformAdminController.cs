using System.Globalization;
using System.Security.Claims;
using ArggonStores.Api.Auth.PlatformAdmin;
using ArggonStores.Api.RateLimiting;
using ArggonStores.Application.PlatformAdmin;
using ArggonStores.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ArggonStores.Api.Controllers;

/// <summary>
/// #1093 PlatformAdmin surface. S4 — first Platform catalog master edit + insert-only audit.
/// F14 — Bearer-only. F18 — <see cref="PlatformAdminAuthDefaults.PolicyName"/>.
/// F5 / S3 — <see cref="PlatformAdminAuthDefaults.RequireRecentStepUpPolicyName"/> on every admin route.
/// F19 — hidden with 404 while <c>PlatformAdmin:Enabled</c> is false (middleware gate).
/// F15 — write routes rate-limited post-auth by <c>PlatformAdminWriteRateLimitMiddleware</c> (validated oid).
/// </summary>
[ApiController]
[Route("api/platform-admin")]
[Authorize(Policy = PlatformAdminAuthDefaults.PolicyName)]
[Authorize(Policy = PlatformAdminAuthDefaults.RequireRecentStepUpPolicyName)]
public sealed class PlatformAdminController : ControllerBase
{
    private readonly IPlatformCatalogService _catalog;
    private readonly ILogger<PlatformAdminController> _logger;

    public PlatformAdminController(
        IPlatformCatalogService catalog,
        ILogger<PlatformAdminController> logger)
    {
        _catalog = catalog;
        _logger = logger;
    }

    /// <summary>
    /// Authenticated ping so A1–A9 can exercise the scheme + policy + step-up without a write.
    /// </summary>
    [HttpGet("ping")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult Ping()
    {
        return Ok(new { status = "ok", surface = "platform-admin", slice = "1093-s4" });
    }

    /// <summary>
    /// Stub write so A5 can exercise RequireRecentStepUp on a state-changing verb.
    /// </summary>
    [HttpPost("step-up-check")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public IActionResult StepUpCheck()
    {
        return Ok(new { status = "ok", surface = "platform-admin", gate = "RequireRecentStepUp" });
    }

    /// <summary>
    /// #1093 S4 — edit a Platform-owned catalog product; writes one insert-only audit row in the same txn (A6).
    /// Does not touch store price, stock, fiscal, CUIT, MP, sales or customers.
    /// </summary>
    [HttpPut("products/{id:guid}")]
    [ProducesResponseType(typeof(PlatformProductDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<PlatformProductDto>> UpdatePlatformProduct(
        Guid id,
        [FromBody] UpdatePlatformProductRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var actor = BuildActor();
            var updated = await _catalog.UpdatePlatformProductAsync(id, request, actor, cancellationToken);
            if (updated is null)
                return NotFound();
            return Ok(updated);
        }
        catch (CatalogOwnershipException)
        {
            return Forbid();
        }
        catch (PlatformCatalogConflictException ex)
        {
            _logger.LogWarning(ex, "Platform catalog edit conflict for product {ProductId}", id);
            // Generic voseo copy only — never echo Postgres sqlState / constraint names (leak).
            return Conflict(ex.Message);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Platform catalog edit rejected for product {ProductId}", id);
            return BadRequest(ex.Message);
        }
    }

    private PlatformAuditActor BuildActor()
    {
        var oid = User.FindFirstValue(PlatformAdminAuthDefaults.ObjectIdClaimType)
            ?? User.FindFirstValue(PlatformAdminAuthDefaults.ObjectIdClaimTypeMapped);
        if (string.IsNullOrWhiteSpace(oid))
            throw new DomainValidationException("Admin principal is missing oid.");

        var tid = User.FindFirstValue(PlatformAdminAuthDefaults.TenantIdClaimType)
            ?? User.FindFirstValue(PlatformAdminAuthDefaults.TenantIdClaimTypeMapped);
        if (string.IsNullOrWhiteSpace(tid))
            throw new DomainValidationException("Admin principal is missing tid.");

        long? authTime = null;
        var authTimeRaw = User.FindFirstValue(PlatformAdminAuthDefaults.AuthTimeClaimType);
        if (long.TryParse(authTimeRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var at))
            authTime = at;

        var amr = string.Join(
            ',',
            User.FindAll(PlatformAdminAuthDefaults.AmrClaimType)
                .Concat(User.FindAll(PlatformAdminAuthDefaults.AmrClaimTypeMapped))
                .Select(c => c.Value)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Distinct(StringComparer.Ordinal));

        var acrs = string.Join(
            ',',
            User.FindAll(PlatformAdminAuthDefaults.AcrsClaimType)
                .Select(c => c.Value)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Distinct(StringComparer.Ordinal));

        var correlationId = Guid.TryParse(HttpContext.TraceIdentifier, out var parsed)
            ? parsed
            : Guid.NewGuid();

        return new PlatformAuditActor
        {
            ActorOid = oid,
            ActorTid = tid,
            AuthTime = authTime,
            AmrSummary = string.IsNullOrEmpty(amr) ? null : amr,
            AcrsSummary = string.IsNullOrEmpty(acrs) ? null : acrs,
            CorrelationId = correlationId,
        };
    }
}
