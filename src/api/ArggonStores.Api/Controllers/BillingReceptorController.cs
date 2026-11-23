using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Api.RateLimiting;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Shared.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Controllers;








[ApiController]
[Route("api/billing/receptor")]
[Authorize(Roles = "Manager")]
[RequireStore]
public sealed class BillingReceptorController : ControllerBase
{
    private readonly IReceptorProfileService _receptor;
    private readonly BillingOptions _billing;

    public BillingReceptorController(IReceptorProfileService receptor, IOptions<BillingOptions> billing)
    {
        _receptor = receptor;
        _billing = billing.Value;
    }


    [HttpGet("condition-options")]
    [StoreAccessAllow(StoreAccessAllowKind.Billing)]
    [ProducesResponseType(typeof(ReceptorConditionOptionsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetConditionOptions(CancellationToken cancellationToken)
    {
        if (!_billing.SubscriptionsEnabled)
            return NotFound();
        if (User.GetStoreId() is null)
            return Forbid();

        var options = await _receptor.GetOptionsAsync(cancellationToken);
        return options is null
            ? StatusCode(StatusCodes.Status503ServiceUnavailable, Problem(
                ReceptorProfileErrorCodes.OptionsUnavailable,
                "No pudimos cargar las condiciones frente al IVA.",
                StatusCodes.Status503ServiceUnavailable))
            : Ok(options);
    }

    [HttpGet]
    [StoreAccessAllow(StoreAccessAllowKind.Billing)]
    [ProducesResponseType(typeof(ReceptorProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProfile(CancellationToken cancellationToken)
    {
        if (!_billing.SubscriptionsEnabled)
            return NotFound();
        if (User.GetStoreId() is not { } storeId)
            return Forbid();

        return Ok(await _receptor.GetProfileAsync(storeId, cancellationToken));
    }

    [HttpPut]
    [StoreAccessAllow(StoreAccessAllowKind.Billing)]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ProducesResponseType(typeof(ReceptorProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> PutProfile(
        [FromBody] UpdateReceptorProfileRequest? body,
        CancellationToken cancellationToken)
    {
        if (!_billing.SubscriptionsEnabled)
            return NotFound();
        if (User.GetStoreId() is not { } storeId)
            return Forbid();

        var result = await _receptor.SaveAsync(storeId, body ?? new UpdateReceptorProfileRequest(), cancellationToken);
        return result switch
        {
            ReceptorSaveResult.Ok ok => Ok(ok.Profile),
            ReceptorSaveResult.Invalid invalid => BadRequest(new ValidationProblemDetails(
                invalid.Errors.ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal))
            {
                Title = ReceptorProfileErrorCodes.Validation,
                Status = StatusCodes.Status400BadRequest,
                Type = "about:blank",
                Extensions = { ["code"] = ReceptorProfileErrorCodes.Validation },
            }),
            ReceptorSaveResult.Conflict => Conflict(Problem(
                ReceptorProfileErrorCodes.VersionConflict,
                "Alguien cambió estos datos mientras editabas. Recargá para ver la versión actual.",
                StatusCodes.Status409Conflict)),
            ReceptorSaveResult.OptionsUnavailable => StatusCode(StatusCodes.Status503ServiceUnavailable, Problem(
                ReceptorProfileErrorCodes.OptionsUnavailable,
                "No pudimos cargar las condiciones frente al IVA.",
                StatusCodes.Status503ServiceUnavailable)),
            ReceptorSaveResult.StoreNotFound => NotFound(),
            _ => StatusCode(StatusCodes.Status500InternalServerError),
        };
    }

    private static ProblemDetails Problem(string code, string detail, int status) => new()
    {
        Title = code,
        Detail = detail,
        Status = status,
        Type = "about:blank",
        Extensions = { ["code"] = code },
    };
}
