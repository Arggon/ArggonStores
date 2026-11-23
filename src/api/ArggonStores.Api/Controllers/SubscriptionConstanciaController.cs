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





    [HttpGet("{id:guid}/download")]
    [StoreAccessAllow(StoreAccessAllowKind.Billing)]
    [Produces("application/pdf")]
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

        var issuedArt = ConstanciaDocumentPdf.FormatIssuedAtArt(row.CreatedAt);
        var pdf = ConstanciaDocumentPdf.Render(row.Kind, row.TramiteId, issuedArt, row.ContentBody);

        var safe = string.Concat(row.TramiteId.Select(SanitizeFileNameChar));
        if (string.IsNullOrWhiteSpace(safe))
            safe = row.Id.ToString("N");
        return File(pdf, "application/pdf", $"constancia-{safe}.pdf");
    }

    private static char SanitizeFileNameChar(char ch) =>
        char.IsControl(ch) || ch is '/' or '\\' or ':' or '"' ? '-' : ch;
}
