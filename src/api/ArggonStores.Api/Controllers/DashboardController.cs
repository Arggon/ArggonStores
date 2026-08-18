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
public class DashboardController : ControllerBase
{
    private readonly IDashboardService _dashboardService;

    public DashboardController(IDashboardService dashboardService)
    {
        _dashboardService = dashboardService;
    }

    [HttpGet("stats")]
    public async Task<IActionResult> GetStats()
    {
        try
        {
            var storeId = User.GetStoreId();
            if (storeId is null)
                return Forbid();
            var result = await _dashboardService.GetStatsAsync(storeId, HttpContext.RequestAborted);
            return Ok(result);
        }
        catch (Exception)
        {
            return StatusCode(500);
        }
    }
}
