using System.Text;
using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Api.RateLimiting;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Shared.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Controllers;

/// <summary>
/// Tenant-scoped read-only constancia view/download for Mi suscripción (#1207).
/// Gated by <c>Billing:ConstanciaViewEnabled</c> (default off). Does not send email.
/// </summary>
[ApiController]
[Route("api/billing/subscription/constancias")]
[Authorize(Roles = "Manager")]
[RequireStore]
[EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
public sealed class SubscriptionConstanciaController : ControllerBase
{
    private readonly ISubscriptionConstanciaQueries _queries;
    private readonly BillingOptions _options;

    public SubscriptionConstanciaController(
        ISubscriptionConstanciaQueries queries,
        IOptions<BillingOptions> options)
    {
        _queries = queries;
        _options = options.Value;
    }

    /// <summary>List this store's constancias (newest first). 404 while the view flag is off.</summary>
    [HttpGet]
    [StoreAccessAllow(StoreAccessAllowKind.Billing)]
    [ProducesResponseType(typeof(IReadOnlyList<SubscriptionConstanciaSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<SubscriptionConstanciaSummaryDto>>> List(CancellationToken cancellationToken)
    {
        if (!_options.SubscriptionsEnabled || !_options.ConstanciaViewEnabled)
            return NotFound();

        if (User.GetStoreId() is not { } storeId)
            return Forbid();

        var rows = await _queries.ListForStoreAsync(storeId, cancellationToken).ConfigureAwait(false);
        return Ok(rows);
    }

    /// <summary>Get one constancia including frozen ContentBody. 404 while flag off or not found.</summary>
    [HttpGet("{id:guid}")]
    [StoreAccessAllow(StoreAccessAllowKind.Billing)]
    [ProducesResponseType(typeof(SubscriptionConstanciaDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SubscriptionConstanciaDetailDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        if (!_options.SubscriptionsEnabled || !_options.ConstanciaViewEnabled)
            return NotFound();

        if (User.GetStoreId() is not { } storeId)
            return Forbid();

        var row = await _queries.GetForStoreAsync(storeId, id, cancellationToken).ConfigureAwait(false);
        if (row is null)
            return NotFound();

        return Ok(row);
    }

    /// <summary>Download ContentBody as UTF-8 text/plain. Filename uses the trámite id only.</summary>
    [HttpGet("{id:guid}/download")]
    [StoreAccessAllow(StoreAccessAllowKind.Billing)]
    [Produces("text/plain")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download(Guid id, CancellationToken cancellationToken)
    {
        if (!_options.SubscriptionsEnabled || !_options.ConstanciaViewEnabled)
            return NotFound();

        if (User.GetStoreId() is not { } storeId)
            return Forbid();

        var row = await _queries.GetForStoreAsync(storeId, id, cancellationToken).ConfigureAwait(false);
        if (row is null)
            return NotFound();

        var bytes = Encoding.UTF8.GetBytes(row.ContentBody);
        // TramiteId is server-issued (BAJA-/ARREP- prefix + digits); strip path separators only.
        var safe = string.Concat(row.TramiteId.Select(ch => ch is '/' or '\\' or ':' ? '-' : ch));
        if (string.IsNullOrWhiteSpace(safe))
            safe = row.Id.ToString("N");
        return File(bytes, "text/plain; charset=utf-8", $"constancia-{safe}.txt");
    }
}
