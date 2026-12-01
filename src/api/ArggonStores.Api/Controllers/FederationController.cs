using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Api.RateLimiting;
using ArggonStores.Application.Common;
using ArggonStores.Application.Federation;
using ArggonStores.Infrastructure.Federation;
using ArggonStores.Shared.Federation;
using ArggonStores.Shared.Products;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/federation")]
public sealed class FederationController : ControllerBase
{
    private readonly IFederationDirectoryService _directoryService;
    private readonly ICloudFederationSyncCoordinator _syncCoordinator;
    private readonly IDeploymentModePolicy _deploymentModePolicy;

    public FederationController(
        IFederationDirectoryService directoryService,
        ICloudFederationSyncCoordinator syncCoordinator,
        IDeploymentModePolicy deploymentModePolicy)
    {
        _directoryService = directoryService;
        _syncCoordinator = syncCoordinator;
        _deploymentModePolicy = deploymentModePolicy;
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [RequireMarketplaceEnabled]
    [EnableRateLimiting(RateLimitPolicies.Register)]
    public async Task<ActionResult<RegisterFederatedStoreResponse>> Register(
        [FromBody] RegisterFederatedStoreRequest request)
    {
        if (!_deploymentModePolicy.IsMarketplaceEnabled)
            return NotFound();

        try
        {
            var response = await _directoryService.RegisterAsync(request, HttpContext.RequestAborted);
            return Created($"/api/federation/stores/{response.InstanceId}", response);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPut("stores/{instanceId:guid}/catalog")]
    [AllowAnonymous]
    [RequireMarketplaceEnabled]
    [EnableRateLimiting(RateLimitPolicies.Webhook)]
    public async Task<ActionResult<SyncFederatedCatalogResponse>> SyncCatalog(
        Guid instanceId,
        [FromBody] SyncFederatedCatalogRequest request)
    {
        if (!_deploymentModePolicy.IsMarketplaceEnabled)
            return NotFound();

        var apiKey = Request.Headers[HttpCloudFederationClient.FederationKeyHeader].ToString();
        var result = await _directoryService.SyncCatalogAsync(
            instanceId,
            apiKey,
            request,
            HttpContext.RequestAborted);

        return result.Outcome switch
        {
            FederationSyncOutcome.Ok => Ok(result.Response),
            FederationSyncOutcome.NotFound => NotFound(new { error = result.Error }),
            FederationSyncOutcome.Unauthorized => Unauthorized(new { error = result.Error }),
            FederationSyncOutcome.InvalidUrl => BadRequest(new { error = result.Error }),
            _ => BadRequest(new { error = result.Error })
        };
    }

    [HttpGet("catalog/master")]
    [AllowAnonymous]
    [RequireMarketplaceEnabled]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    public async Task<ActionResult<PaginatedResponse<MasterCatalogItemDto>>> GetMasterCatalog(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 100)
    {
        if (!_deploymentModePolicy.IsMarketplaceEnabled)
            return NotFound();

        var response = await _directoryService.GetMasterCatalogAsync(page, pageSize, HttpContext.RequestAborted);
        return Ok(response);
    }

    [HttpGet("status")]
    [Authorize(Roles = "Manager")]
    [RequireStore]
    public async Task<ActionResult<FederationStatusDto>> GetStatus()
    {
        if (User.GetStoreId() is not { } storeId)
            return Forbid();

        var status = await _syncCoordinator.GetStatusAsync(storeId, HttpContext.RequestAborted);
        return Ok(status);
    }

    [HttpPost("sync")]
    [Authorize(Roles = "Manager")]
    [RequireStore]
    public async Task<ActionResult<FederationStatusDto>> TriggerSync(
        [FromBody] TriggerFederationSyncRequest? request = null)
    {
        if (User.GetStoreId() is not { } storeId)
            return Forbid();

        var status = await _syncCoordinator.RegisterOrSyncStoreAsync(
            storeId,
            request?.PublicStorefrontUrl,
            HttpContext.RequestAborted);
        return Ok(status);
    }
}
