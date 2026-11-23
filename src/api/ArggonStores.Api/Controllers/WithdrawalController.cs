using ArggonStores.Api.Extensions;
using ArggonStores.Api.RateLimiting;
using ArggonStores.Application.Orders;
using ArggonStores.Shared.Store;
using ErrorOr;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Controllers;









[ApiController]
[Route("api/storefront/withdrawal-requests")]
public class WithdrawalController : ControllerBase
{
    private readonly IWithdrawalService _withdrawalService;
    private readonly WithdrawalOptions _options;

    public WithdrawalController(IWithdrawalService withdrawalService, IOptions<WithdrawalOptions> options)
    {
        _withdrawalService = withdrawalService;
        _options = options.Value;
    }

    private bool Enabled => _options.WithdrawalRequestsEnabled;


    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] WithdrawalRequestCreateRequest request, CancellationToken cancellationToken)
    {
        if (!Enabled)
            return NotFound();

        var result = await _withdrawalService.CreateAsync(request, cancellationToken);
        return result.IsError ? MapError(result.FirstError) : Ok(result.Value);
    }


    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    [HttpGet("{orderId:guid}")]
    public async Task<IActionResult> GetStatus(Guid orderId, [FromQuery] string claimCode, CancellationToken cancellationToken)
    {
        if (!Enabled)
            return NotFound();

        var result = await _withdrawalService.GetPublicStatusAsync(orderId, claimCode ?? string.Empty, cancellationToken);
        return result.IsError ? MapError(result.FirstError) : Ok(result.Value);
    }


    [Authorize(Roles = "Manager,Cashier")]
    [HttpGet("merchant")]
    public async Task<IActionResult> ListForStore(CancellationToken cancellationToken)
    {
        if (!Enabled)
            return NotFound();

        if (User.GetStoreId() is not { } storeId)
            return Unauthorized(new { error = "Missing store scope." });

        var result = await _withdrawalService.ListForStoreAsync(storeId, cancellationToken);
        return result.IsError ? MapError(result.FirstError) : Ok(result.Value);
    }

    [Authorize(Roles = "Manager,Cashier")]
    [HttpPost("merchant/{id:guid}/accept")]
    public async Task<IActionResult> Accept(Guid id, CancellationToken cancellationToken)
    {
        if (!Enabled)
            return NotFound();

        if (User.GetStoreId() is not { } storeId)
            return Unauthorized(new { error = "Missing store scope." });

        var result = await _withdrawalService.AcceptAsync(storeId, id, cancellationToken);
        return result.IsError ? MapError(result.FirstError) : Ok(result.Value);
    }

    [Authorize(Roles = "Manager,Cashier")]
    [HttpPost("merchant/{id:guid}/reject")]
    public async Task<IActionResult> Reject(Guid id, [FromBody] WithdrawalRejectRequest request, CancellationToken cancellationToken)
    {
        if (!Enabled)
            return NotFound();

        if (User.GetStoreId() is not { } storeId)
            return Unauthorized(new { error = "Missing store scope." });

        var result = await _withdrawalService.RejectAsync(storeId, id, request, cancellationToken);
        return result.IsError ? MapError(result.FirstError) : Ok(result.Value);
    }





    [Authorize(Roles = "Manager,Cashier")]
    [HttpPost("merchant/{id:guid}/refunded")]
    public async Task<IActionResult> MarkRefunded(Guid id, [FromBody] WithdrawalRefundedRequest request, CancellationToken cancellationToken)
    {
        if (!Enabled)
            return NotFound();

        if (User.GetStoreId() is not { } storeId)
            return Unauthorized(new { error = "Missing store scope." });

        var result = await _withdrawalService.MarkRefundedAsync(storeId, id, request, cancellationToken);
        return result.IsError ? MapError(result.FirstError) : Ok(result.Value);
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
