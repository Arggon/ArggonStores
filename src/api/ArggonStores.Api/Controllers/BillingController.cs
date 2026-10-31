using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Application.Billing;
using ArggonStores.Shared.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ArggonStores.Api.RateLimiting;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Controllers;

/// <summary>
/// Subscription access + Manager subscription UI (#973 Slice 2 / #975).
/// Cancel/withdraw POSTs stay unimplemented until later #973 slices own the lifecycle
/// commands — and stay unexposed while <c>Billing:SelfServiceCancelEnabled</c> is false (#745 A).
/// </summary>
[ApiController]
[Route("api/billing")]
[Authorize(Roles = "Manager")]
[RequireStore]
public sealed class BillingController : ControllerBase
{
    private readonly IStoreSubscriptionAccessCache _accessCache;
    private readonly IStoreAccessEvaluator _evaluator;
    private readonly ISubscriptionBillingQueries _queries;
    private readonly IStartPreapprovalHandler _startPreapproval;
    private readonly BillingOptions _options;
    private readonly TimeProvider _time;

    public BillingController(
        IStoreSubscriptionAccessCache accessCache,
        IStoreAccessEvaluator evaluator,
        ISubscriptionBillingQueries queries,
        IStartPreapprovalHandler startPreapproval,
        IOptions<BillingOptions> options,
        TimeProvider time)
    {
        _accessCache = accessCache;
        _evaluator = evaluator;
        _queries = queries;
        _startPreapproval = startPreapproval;
        _options = options.Value;
        _time = time;
    }

    /// <summary>Capability probe for Manager UI (StoreMetaRead OR Billing).</summary>
    [HttpGet("access")]
    [StoreAccessAllow(StoreAccessAllowKind.StoreMetaRead)]
    [StoreAccessAllow(StoreAccessAllowKind.Billing)]
    public async Task<IActionResult> GetAccess(CancellationToken cancellationToken)
    {
        if (User.GetStoreId() is not { } storeId)
            return Forbid();

        if (!_options.SubscriptionsEnabled)
        {
            return Ok(new
            {
                subscriptionsEnabled = false,
                status = (string?)null,
                accessMode = (string?)null,
                capabilities = StoreAccessCapabilities.Full(),
            });
        }

        var view = await _accessCache.GetAsync(storeId, cancellationToken);
        view ??= StoreSubscriptionView.FromRaw(
            Domain.Enums.SubscriptionStatus.Cancelled,
            null,
            null,
            DateTime.UnixEpoch);
        var caps = _evaluator.Evaluate(view, _time.GetUtcNow().UtcDateTime);
        return Ok(new
        {
            subscriptionsEnabled = true,
            status = view.Status.ToString(),
            accessMode = view.AccessModeRaw?.ToString(),
            capabilities = caps,
        });
    }

    [HttpGet("subscription")]
    [StoreAccessAllow(StoreAccessAllowKind.Billing)]
    [ProducesResponseType(typeof(StoreSubscriptionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StoreSubscriptionDto>> GetSubscription(CancellationToken cancellationToken)
    {
        if (!_options.SubscriptionsEnabled)
            return NotFound();

        if (User.GetStoreId() is not { } storeId)
            return Forbid();

        var sub = await _queries.GetStoreSubscriptionAsync(storeId, cancellationToken);
        if (sub is null)
            return NotFound();

        return Ok(sub);
    }

    /// <summary>
    /// Stub recovery POST (Finance #1013 / T-gate-3b). Always 200 when CanUseBilling;
    /// real preapproval create lands in Slice 3/5.
    /// </summary>
    [HttpPost("resubscribe-stub")]
    [StoreAccessAllow(StoreAccessAllowKind.Billing)]
    public IActionResult ResubscribeStub()
    {
        if (!_options.SubscriptionsEnabled)
            return NotFound();
        if (User.GetStoreId() is null)
            return Forbid();
        return Ok(new { accepted = true, stub = true });
    }

    /// <summary>BOTÓN DE BAJA DE SERVICIO — lifecycle write lands in #973.</summary>
    [HttpPost("subscription/baja")]
    [StoreAccessAllow(StoreAccessAllowKind.Billing)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status501NotImplemented)]
    public ActionResult<SubscriptionActionResultDto> RequestBaja([FromBody] SubscriptionCancelRequest _)
    {
        if (!_options.SubscriptionsEnabled)
            return NotFound();
        // #745 A: stay 404 until #973 wires cancel end to end (prod flag stays off).
        if (!_options.SelfServiceCancelEnabled)
            return NotFound();

        return StatusCode(StatusCodes.Status501NotImplemented, new SubscriptionActionResultDto
        {
            Ok = false,
            Message = "Esta acción todavía no está disponible.",
        });
    }

    /// <summary>BOTÓN DE ARREPENTIMIENTO — lifecycle write lands in #973.</summary>
    [HttpPost("subscription/arrepentimiento")]
    [StoreAccessAllow(StoreAccessAllowKind.Billing)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status501NotImplemented)]
    public ActionResult<SubscriptionActionResultDto> RequestArrepentimiento([FromBody] SubscriptionCancelRequest _)
    {
        if (!_options.SubscriptionsEnabled)
            return NotFound();
        // #745 A: stay 404 until #973 wires withdrawal end to end (prod flag stays off).
        if (!_options.SelfServiceCancelEnabled)
            return NotFound();

        return StatusCode(StatusCodes.Status501NotImplemented, new SubscriptionActionResultDto
        {
            Ok = false,
            Message = "Esta acción todavía no está disponible.",
        });
    }
    /// <summary>
    /// Start a platform Mercado Pago hosted preapproval (#973 Slice 3a).
    /// Amount comes from the server plan row; client amount/planCode/preapprovalPlanId → 400.
    /// Response <c>initPoint</c> is a full-page MP URL — never embed a card brick with amount.
    /// </summary>
    [HttpPost("preapproval/start")]
    [StoreAccessAllow(StoreAccessAllowKind.Billing)]
    [EnableRateLimiting(RateLimitPolicies.BillingPreapproval)]
    [ProducesResponseType(typeof(StartPreapprovalResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> StartPreapproval(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] StartPreapprovalRequest? body,
        CancellationToken cancellationToken)
    {
        if (!_options.SubscriptionsEnabled)
            return NotFound();

        if (User.GetStoreId() is not { } storeId)
            return Forbid();

        var result = await _startPreapproval.HandleAsync(
            storeId,
            body ?? new StartPreapprovalRequest(),
            cancellationToken);

        return result switch
        {
            StartPreapprovalResult.Ok ok => Ok(ok.Response),
            StartPreapprovalResult.FlagOff => NotFound(),
            StartPreapprovalResult.NotFound nf => NotFound(Problem("not_found", nf.Detail, StatusCodes.Status404NotFound)),
            StartPreapprovalResult.BadRequest br => BadRequest(Problem(br.Code, br.Detail, StatusCodes.Status400BadRequest)),
            StartPreapprovalResult.Conflict cf => Conflict(Problem(cf.Code, cf.Detail, StatusCodes.Status409Conflict)),
            StartPreapprovalResult.UpstreamUnavailable u => StatusCode(
                StatusCodes.Status502BadGateway,
                Problem(u.Code, u.Detail, StatusCodes.Status502BadGateway)),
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
