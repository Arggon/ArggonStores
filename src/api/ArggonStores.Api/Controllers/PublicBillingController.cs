using ArggonStores.Api.Filters;
using ArggonStores.Api.RateLimiting;
using ArggonStores.Application.Billing;
using ArggonStores.Shared.Billing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.RateLimiting;

namespace ArggonStores.Api.Controllers;

/// <summary>Anonymous read of published subscription bands for /marketplace/planes (#975).</summary>
[ApiController]
[Route("api/public/billing")]
[EnableRateLimiting(RateLimitPolicies.PublicRead)]
public sealed class PublicBillingController : ControllerBase
{
    private readonly ISubscriptionBillingQueries _queries;

    public PublicBillingController(ISubscriptionBillingQueries queries) => _queries = queries;

    [HttpGet("plans")]
    [OutputCache(PolicyName = CachePolicies.PublicRead)]
    [ResponseCache(CacheProfileName = CachePolicies.PublicRead)]
    [CacheSuccessfulResponsesOnly]
    [ProducesResponseType(typeof(IReadOnlyList<SubscriptionPlanDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SubscriptionPlanDto>>> GetPublishedPlans(CancellationToken cancellationToken)
    {
        var plans = await _queries.GetPublishedPlansAsync(cancellationToken);
        return Ok(plans);
    }
}
