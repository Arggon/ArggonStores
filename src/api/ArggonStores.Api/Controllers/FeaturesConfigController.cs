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

    public FeaturesConfigController(ITaxPolicy taxPolicy, IOptions<WithdrawalOptions> withdrawalOptions)
    {
        _taxPolicy = taxPolicy;
        _withdrawalOptions = withdrawalOptions.Value;
    }


    [HttpGet("features")]
    public ActionResult<FeaturesConfigResponse> GetFeatures()
    {
        return Ok(new FeaturesConfigResponse(_taxPolicy.TaxesEnabled, _withdrawalOptions.WithdrawalRequestsEnabled));
    }
}


public sealed record FeaturesConfigResponse(bool TaxesEnabled, bool WithdrawalRequestsEnabled);
