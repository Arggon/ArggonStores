using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Application.Dashboard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
[Authorize(Roles = "Manager")]
[RequireStore]
[StoreAccessAllow(StoreAccessAllowKind.CatalogRead)]
public class DashboardController : ControllerBase
{
    private readonly IDashboardService _dashboardService;
    private readonly ILogger<DashboardController> _logger;

    public DashboardController(IDashboardService dashboardService, ILogger<DashboardController> logger)
    {
        _dashboardService = dashboardService;
        _logger = logger;
    }

    [HttpGet("stats")]
    public async Task<IActionResult> GetStats()
    {
        Guid? storeId = null;
        try
        {
            storeId = User.GetStoreId();
            if (storeId is null)
                return Forbid();
            var result = await _dashboardService.GetStatsAsync(storeId, HttpContext.RequestAborted);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting dashboard stats for store {StoreId}", storeId);
            return StatusCode(500);
        }
    }
}
