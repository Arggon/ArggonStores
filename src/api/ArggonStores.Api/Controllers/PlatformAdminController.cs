using ArggonStores.Api.Auth.PlatformAdmin;
using ArggonStores.Api.RateLimiting;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing.Ops;
using ArggonStores.Application.PlatformAdmin;
using ArggonStores.Application.Retention;
using ArggonStores.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Controllers;















[ApiController]
[Route("api/platform-admin")]
[Authorize(Policy = PlatformAdminAuthDefaults.PolicyName)]
[Authorize(Policy = PlatformAdminAuthDefaults.RequireRecentStepUpPolicyName)]
public sealed class PlatformAdminController : ControllerBase
{
    private readonly IPlatformCatalogService _catalog;
    private readonly IOperationalPurgeAuthorizationService _purgeAuthorizations;
    private readonly IPlatformInvoiceOpsService _invoiceOps;
    private readonly BillingOptions _billing;
    private readonly ILogger<PlatformAdminController> _logger;

    public PlatformAdminController(
        IPlatformCatalogService catalog,
        IOperationalPurgeAuthorizationService purgeAuthorizations,
        IPlatformInvoiceOpsService invoiceOps,
        IOptions<BillingOptions> billing,
        ILogger<PlatformAdminController> logger)
    {
        _catalog = catalog;
        _purgeAuthorizations = purgeAuthorizations;
        _invoiceOps = invoiceOps;
        _billing = billing.Value;
        _logger = logger;
    }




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

            return Conflict(ex.Message);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Platform catalog edit rejected for product {ProductId}", id);
            return BadRequest(ex.Message);
        }
    }







    [HttpPost("stores/{storeId:guid}/operational-purge-authorizations")]
    [ProducesResponseType(typeof(OperationalPurgeAuthorizationDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<OperationalPurgeAuthorizationDto>> CreateOperationalPurgeAuthorization(
        Guid storeId,
        [FromBody] CreateOperationalPurgeAuthorizationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var actor = BuildActor();
            var created = await _purgeAuthorizations.CreateAsync(storeId, request, actor, cancellationToken);
            if (created is null)
                return NotFound();
            return Created(
                $"/api/platform-admin/stores/{storeId}/operational-purge-authorizations/{created.Id}",
                created);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Operational purge authorization rejected for store {StoreId}", storeId);
            return BadRequest(ex.Message);
        }
    }








    [HttpGet("billing/invoice-hooks/needs-receptor")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ProducesResponseType(typeof(PlatformInvoiceParkedHooksResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ListParkedInvoiceHooks(
        [FromQuery] int take = PlatformInvoiceOpsService.DefaultLimit,
        CancellationToken cancellationToken = default)
    {
        if (!_billing.PlatformInvoiceOpsEnabled)
            return NotFound();

        return Ok(await _invoiceOps.GetParkedHooksAsync(take, cancellationToken));
    }






    [HttpPost("billing/invoice-hooks/{hookId:guid}/requeue-with-date")]
    [ProducesResponseType(typeof(ParkedInvoiceHookResolutionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RequeueParkedInvoiceHookWithDate(
        Guid hookId,
        [FromBody] RequeueParkedInvoiceHookRequest request,
        CancellationToken cancellationToken)
    {
        if (!_billing.PlatformInvoiceOpsEnabled)
            return NotFound();

        try
        {
            var actor = BuildActor();
            var result = await _invoiceOps.RequeueWithInvoiceDateAsync(hookId, request, actor, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (PlatformInvoiceHookConflictException ex)
        {
            _logger.LogWarning("Platform invoice hook {HookId} re-date refused: {Code}", hookId, ex.Code);
            return Conflict(Problem(ex.Code, StatusCodes.Status409Conflict));
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning("Platform invoice hook {HookId} re-date rejected: {Message}", hookId, ex.Message);
            return BadRequest(Problem("validation", StatusCodes.Status400BadRequest, ex.Message));
        }
    }





    [HttpPost("billing/invoice-hooks/{hookId:guid}/close-not-invoiceable")]
    [ProducesResponseType(typeof(ParkedInvoiceHookResolutionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> CloseParkedInvoiceHookAsNotInvoiceable(
        Guid hookId,
        [FromBody] CloseParkedInvoiceHookRequest request,
        CancellationToken cancellationToken)
    {
        if (!_billing.PlatformInvoiceOpsEnabled)
            return NotFound();

        try
        {
            var actor = BuildActor();
            var result = await _invoiceOps.CloseAsNotInvoiceableAsync(hookId, request, actor, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (PlatformInvoiceHookConflictException ex)
        {
            _logger.LogWarning("Platform invoice hook {HookId} close refused: {Code}", hookId, ex.Code);
            return Conflict(Problem(ex.Code, StatusCodes.Status409Conflict));
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning("Platform invoice hook {HookId} close rejected: {Message}", hookId, ex.Message);
            return BadRequest(Problem("validation", StatusCodes.Status400BadRequest, ex.Message));
        }
    }

    private static ProblemDetails Problem(string code, int status, string? detail = null) => new()
    {
        Title = code,
        Detail = detail,
        Status = status,
        Type = "about:blank",
        Extensions = { ["code"] = code },
    };

    private PlatformAuditActor BuildActor() => PlatformAuditActorBuilder.Build(User, HttpContext);
}
