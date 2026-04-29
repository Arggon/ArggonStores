using System.Security.Claims;
using ArggonStores.Application.Services;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
[Authorize(Roles = "Manager")]
public class DashboardController : ControllerBase
{
    private readonly DashboardService _dashboardService;
    private readonly PosDbContext _context;

    public DashboardController(DashboardService dashboardService, PosDbContext context)
    {
        _dashboardService = dashboardService;
        _context = context;
    }

    [HttpGet("stats")]
    public async Task<IActionResult> GetStats()
    {
        if (!await _context.Stores.AnyAsync())
        {
            var legacyResult = await _dashboardService.GetStatsAsync();
            return Ok(legacyResult);
        }

        var userIdValue = User.FindFirstValue("UserId");
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            return Unauthorized();
        }

        var user = await _context.Users.FindAsync(userId);
        if (user is null)
        {
            return Unauthorized();
        }

        if (!user.StoreId.HasValue)
        {
            return Forbid();
        }

        try
        {
            var result = await _dashboardService.GetStatsAsync(user.StoreId.Value);
            return Ok(result);
        }
        catch (Exception)
        {
            return StatusCode(500);
        }
    }
}
