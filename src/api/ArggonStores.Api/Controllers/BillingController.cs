using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Application.Billing;
using ArggonStores.Shared.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

/// <summary>
/// Manager subscription UI reads for #975. Cancel/withdraw POSTs stay unimplemented
/// until #973 owns the lifecycle commands — UI surfaces the 501 as a backend gap.
/// </summary>
[ApiController]
[Route("api/billing")]
[Authorize]
[RequireStore]
public sealed class BillingController : ControllerBase
{
    private readonly ISubscriptionBillingQueries _queries;

    public BillingController(ISubscriptionBillingQueries queries) => _queries = queries;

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
    [ProducesResponseType(StatusCodes.Status501NotImplemented)]
    public ActionResult<SubscriptionActionResultDto> RequestBaja([FromBody] SubscriptionCancelRequest _) =>
        StatusCode(StatusCodes.Status501NotImplemented, new SubscriptionActionResultDto
        {
            Ok = false,
            Message = "La baja todavía no está cableada en el servidor (#973). La UI de #975 ya está lista.",
        });

    /// <summary>BOTÓN DE ARREPENTIMIENTO — lifecycle write lands in #973.</summary>
    [HttpPost("subscription/arrepentimiento")]
    [Authorize(Roles = "Manager")]
    [ProducesResponseType(StatusCodes.Status501NotImplemented)]
    public ActionResult<SubscriptionActionResultDto> RequestArrepentimiento([FromBody] SubscriptionCancelRequest _) =>
        StatusCode(StatusCodes.Status501NotImplemented, new SubscriptionActionResultDto
        {
            Ok = false,
            Message = "El arrepentimiento todavía no está cableado en el servidor (#973). La UI de #975 ya está lista.",
        });
}
