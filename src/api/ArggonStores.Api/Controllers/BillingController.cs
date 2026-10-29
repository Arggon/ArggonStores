using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Application.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Controllers;

/// <summary>
/// Subscription access surface (#973 Slice 2). Preapproval/money paths land in later slices;
/// this ships the capability probe + a Billing-tagged stub POST for recovery tests (Finance T-gate-3b).
/// </summary>
[ApiController]
[Route("api/billing")]
[Authorize(Roles = "Manager")]
[RequireStore]
public sealed class BillingController : ControllerBase
{
    private readonly IStoreSubscriptionAccessCache _accessCache;
    private readonly IStoreAccessEvaluator _evaluator;
    private readonly BillingOptions _options;
    private readonly TimeProvider _time;

    public BillingController(
        IStoreSubscriptionAccessCache accessCache,
        IStoreAccessEvaluator evaluator,
        IOptions<BillingOptions> options,
        TimeProvider time)
    {
        _accessCache = accessCache;
        _evaluator = evaluator;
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

    /// <summary>
    /// Stub recovery POST (Finance #1013 / T-gate-3b). Always 200 when CanUseBilling;
    /// real preapproval create lands in Slice 3/5.
    /// </summary>
    [HttpPost("resubscribe-stub")]
    [StoreAccessAllow(StoreAccessAllowKind.Billing)]
    public IActionResult ResubscribeStub()
    {
        if (User.GetStoreId() is null)
            return Forbid();
        return Ok(new { accepted = true, stub = true });
    }
}
