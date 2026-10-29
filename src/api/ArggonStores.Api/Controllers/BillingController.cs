using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Application.Billing;
using ArggonStores.Shared.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Controllers;

/// <summary>
/// Manager subscription UI reads for #975. Cancel/withdraw POSTs stay unimplemented
/// until #973 owns the lifecycle commands — and stay unexposed while
/// <c>Billing:SelfServiceCancelEnabled</c> is false (#745 A).
/// </summary>
[ApiController]
[Route("api/billing")]
[Authorize]
[RequireStore]
public sealed class BillingController : ControllerBase
{
    private readonly ISubscriptionBillingQueries _queries;
    private readonly BillingOptions _billing;

    public BillingController(ISubscriptionBillingQueries queries, IOptions<BillingOptions> billing)
    {
        _queries = queries;
        _billing = billing.Value;
    }

    [HttpGet("subscription")]
    [Authorize(Roles = "Manager")]
    [ProducesResponseType(typeof(StoreSubscriptionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StoreSubscriptionDto>> GetSubscription(CancellationToken cancellationToken)
    {
        if (User.GetStoreId() is not { } storeId)
            return Forbid();

        var sub = await _queries.GetStoreSubscriptionAsync(storeId, cancellationToken);
        if (sub is null)
            return NotFound();

        return Ok(sub);
    }

    /// <summary>BOTÓN DE BAJA DE SERVICIO — lifecycle write lands in #973.</summary>
    [HttpPost("subscription/baja")]
    [Authorize(Roles = "Manager")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status501NotImplemented)]
    public ActionResult<SubscriptionActionResultDto> RequestBaja([FromBody] SubscriptionCancelRequest _)
    {
        if (!_billing.SelfServiceCancelEnabled)
            return NotFound();

        return StatusCode(StatusCodes.Status501NotImplemented, new SubscriptionActionResultDto
        {
            Ok = false,
            Message = "Esta acción todavía no está disponible. Si necesitás darte de baja o arrepentirte ahora, escribinos a Contacto y lo gestionamos dentro de las 24 h.",
        });
    }

    /// <summary>BOTÓN DE ARREPENTIMIENTO — lifecycle write lands in #973.</summary>
    [HttpPost("subscription/arrepentimiento")]
    [Authorize(Roles = "Manager")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status501NotImplemented)]
    public ActionResult<SubscriptionActionResultDto> RequestArrepentimiento([FromBody] SubscriptionCancelRequest _)
    {
        if (!_billing.SelfServiceCancelEnabled)
            return NotFound();

        return StatusCode(StatusCodes.Status501NotImplemented, new SubscriptionActionResultDto
        {
            Ok = false,
            Message = "Esta acción todavía no está disponible. Si necesitás darte de baja o arrepentirte ahora, escribinos a Contacto y lo gestionamos dentro de las 24 h.",
        });
    }
}
