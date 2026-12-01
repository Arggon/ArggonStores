using ArggonStores.Application.Common;
using ArggonStores.Application.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/config")]
public class FeaturesConfigController : ControllerBase
{
    private readonly ITaxPolicy _taxPolicy;
    private readonly WithdrawalOptions _withdrawalOptions;
    private readonly IDeploymentModePolicy _deploymentModePolicy;

    public FeaturesConfigController(
        ITaxPolicy taxPolicy,
        IOptions<WithdrawalOptions> withdrawalOptions,
        IDeploymentModePolicy deploymentModePolicy)
    {
        _taxPolicy = taxPolicy;
        _withdrawalOptions = withdrawalOptions.Value;
        _deploymentModePolicy = deploymentModePolicy;
    }

    [HttpGet("features")]
    public ActionResult<FeaturesConfigResponse> GetFeatures()
    {
        return Ok(new FeaturesConfigResponse(
            _taxPolicy.TaxesEnabled,
            _withdrawalOptions.WithdrawalRequestsEnabled,
            _deploymentModePolicy.IsMarketplaceEnabled,
            _deploymentModePolicy.IsStorefrontEnabled,
            _deploymentModePolicy.Mode.ToString()));
    }
}

public sealed record FeaturesConfigResponse(
    bool TaxesEnabled,
    bool WithdrawalRequestsEnabled,
    bool MarketplaceEnabled,
    bool StorefrontEnabled,
    string DeploymentMode);
