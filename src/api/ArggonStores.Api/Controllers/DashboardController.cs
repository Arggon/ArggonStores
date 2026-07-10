using System.Security.Claims;
using ArggonStores.Application.Abstractions;
using ArggonStores.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
[Authorize(Roles = "Manager")]
public class DashboardController : ControllerBase
{
    private readonly IDashboardService _dashboardService;
    private readonly IUserRepository _userRepository;

    public DashboardController(IDashboardService dashboardService, IUserRepository userRepository)
    {
        _dashboardService = dashboardService;
        _userRepository = userRepository;
    }

    private async Task<Guid?> GetCurrentUserStoreIdAsync()
    {
        var userIdValue = User.FindFirstValue("UserId")
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdValue is null || !Guid.TryParse(userIdValue, out var userId))
            return null;
        var user = await _userRepository.GetByIdAsync(userId);
        return user?.StoreId;
    }

    [HttpGet("stats")]
    public async Task<IActionResult> GetStats()
    {
        try
        {
            var storeId = await GetCurrentUserStoreIdAsync();
            if (storeId is null)
                return Forbid();
            var result = await _dashboardService.GetStatsAsync(storeId);
            return Ok(result);
        }
        catch (Exception)
        {
            return StatusCode(500);
        }
    }
}
