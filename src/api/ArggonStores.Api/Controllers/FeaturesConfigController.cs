using ArggonStores.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

/// <summary>
/// Anonymous boot-time feature-flag surface (bug-taxes-flag-wasm-blind): the
/// Blazor WASM client cannot read environment variables, so the browser-side
/// <c>Features:Taxes:Enabled</c> would stay pinned to its wwwroot default while
/// the API computes the operator's real value. The WASM bootstrap fetches this
/// endpoint before the host is built and layers the result over its JSON files.
/// Read-only, no PII, so it is anonymous by design.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/config")]
public class FeaturesConfigController : ControllerBase
{
    private readonly ITaxPolicy _taxPolicy;

    public FeaturesConfigController(ITaxPolicy taxPolicy)
    {
        _taxPolicy = taxPolicy;
    }

    /// <summary>The effective, configuration-backed feature flags.</summary>
    [HttpGet("features")]
    public ActionResult<FeaturesConfigResponse> GetFeatures()
    {
        return Ok(new FeaturesConfigResponse(_taxPolicy.TaxesEnabled));
    }
}

/// <summary>Wire payload of <see cref="FeaturesConfigController.GetFeatures"/>.</summary>
public sealed record FeaturesConfigResponse(bool TaxesEnabled);
