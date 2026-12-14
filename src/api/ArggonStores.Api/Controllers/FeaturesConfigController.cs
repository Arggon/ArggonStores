using ArggonStores.Api.RateLimiting;
using ArggonStores.Application.Common;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Privacy;
using ArggonStores.Shared.Privacy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Controllers;

[ApiController]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.PublicRead)]
[Route("api/config")]
public class FeaturesConfigController : ControllerBase
{
    private readonly ITaxPolicy _taxPolicy;
    private readonly WithdrawalOptions _withdrawalOptions;
    private readonly IDeploymentModePolicy _deploymentModePolicy;
    private readonly IInternationalTransferConsentService _dataTransferConsent;

    public FeaturesConfigController(
        ITaxPolicy taxPolicy,
        IOptions<WithdrawalOptions> withdrawalOptions,
        IDeploymentModePolicy deploymentModePolicy,
        IInternationalTransferConsentService dataTransferConsent)
    {
        _taxPolicy = taxPolicy;
        _withdrawalOptions = withdrawalOptions.Value;
        _deploymentModePolicy = deploymentModePolicy;
        _dataTransferConsent = dataTransferConsent;
    }

    [HttpGet("features")]
    public ActionResult<FeaturesConfigResponse> GetFeatures()
    {
        return Ok(new FeaturesConfigResponse(
            _taxPolicy.TaxesEnabled,
            _withdrawalOptions.WithdrawalRequestsEnabled,
            _deploymentModePolicy.IsMarketplaceEnabled,
            _deploymentModePolicy.IsStorefrontEnabled,
            _deploymentModePolicy.Mode.ToString(),
            _dataTransferConsent.Current));
    }
}

public sealed record FeaturesConfigResponse(
    bool TaxesEnabled,
    bool WithdrawalRequestsEnabled,
    bool MarketplaceEnabled,
    bool StorefrontEnabled,
    string DeploymentMode,
    InternationalTransferConsentConfig InternationalTransferConsent);
