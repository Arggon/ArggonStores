using ArggonStores.Api.RateLimiting;
using ArggonStores.Application.Common;
using ArggonStores.Application.Privacy;
using ArggonStores.Shared.Features;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ArggonStores.Api.Controllers;

[ApiController]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.PublicRead)]
[Route("api/config")]
public class FeaturesConfigController : ControllerBase
{
    private readonly ITaxPolicy _taxPolicy;
    private readonly ICapabilityPolicy _capabilityPolicy;
    private readonly IDeploymentModePolicy _deploymentModePolicy;
    private readonly IInternationalTransferConsentService _dataTransferConsent;

    public FeaturesConfigController(
        ITaxPolicy taxPolicy,
        ICapabilityPolicy capabilityPolicy,
        IDeploymentModePolicy deploymentModePolicy,
        IInternationalTransferConsentService dataTransferConsent)
    {
        _taxPolicy = taxPolicy;
        _capabilityPolicy = capabilityPolicy;
        _deploymentModePolicy = deploymentModePolicy;
        _dataTransferConsent = dataTransferConsent;
    }

    [HttpGet("features")]
    public ActionResult<FeaturesConfigResponse> GetFeatures()
    {
        return Ok(new FeaturesConfigResponse(
            _taxPolicy.TaxesEnabled,
            _capabilityPolicy.IsEnabled(Capability.WithdrawalRequests),
            _capabilityPolicy.IsEnabled(Capability.Marketplace),
            _deploymentModePolicy.IsStorefrontEnabled,
            _deploymentModePolicy.Mode.ToString(),
            _dataTransferConsent.Current));
    }
}
