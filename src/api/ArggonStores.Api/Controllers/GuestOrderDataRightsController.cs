using System.Text.Json;
using ArggonStores.Api.Auth;
using ArggonStores.Api.RateLimiting;
using ArggonStores.Application.Auth;
using ArggonStores.Shared.Account;
using ErrorOr;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/storefront/orders/guest")]
public class GuestOrderDataRightsController : ControllerBase
{
    private readonly ICustomerAccountService _accountService;

    public GuestOrderDataRightsController(ICustomerAccountService accountService)
    {
        _accountService = accountService;
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.GuestDataRights)]
    [ValidateCustomerAntiforgery]
    [HttpPost("export")]
    public async Task<IActionResult> Export(
        [FromBody] GuestOrderDataRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _accountService.ExportGuestOrderDataAsync(request, cancellationToken);
        if (result.IsError)
            return MapError(result.FirstError);

        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
        var payload = JsonSerializer.SerializeToUtf8Bytes(
            result.Value,
            new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
        return File(payload, "application/json", $"arggonstores-pedido-{request.OrderId:N}.json");
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.GuestDataRights)]
    [ValidateCustomerAntiforgery]
    [HttpPost("anonymize")]
    public async Task<IActionResult> Anonymize(
        [FromBody] GuestOrderDataRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _accountService.AnonymizeGuestOrderAsync(request, cancellationToken);
        if (result.IsError)
            return MapError(result.FirstError);

        return NoContent();
    }

    private IActionResult MapError(Error error) => error.Type switch
    {
        ErrorType.Validation => BadRequest(new { error = error.Description }),
        ErrorType.NotFound => NotFound(new { error = error.Description }),
        ErrorType.Conflict => Conflict(new { error = error.Description }),
        ErrorType.Unauthorized => Unauthorized(new { error = error.Description }),
        _ => BadRequest(new { error = error.Description })
    };
}
