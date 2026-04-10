using ArggonStores.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
[Authorize(Roles = "Manager")]
public class DashboardController : ControllerBase
{
    private readonly DashboardService _dashboardService;

    public DashboardController(DashboardService dashboardService)
    {
        _dashboardService = dashboardService;
    }

    [HttpGet("stats")]
    public async Task<IActionResult> GetStats()
    {
        try
        {
            var result = await _dashboardService.GetStatsAsync();
            return Ok(result);
        }
        catch (Exception)
        {
            return StatusCode(500);
        }
    }
}
