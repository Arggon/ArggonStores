using ArggonStores.Application.Auth;
using ArggonStores.Shared.Auth;
using System.Threading.RateLimiting;
using ArggonStores.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly IRefreshTokenService _refreshTokenService;
    private readonly IUserRepository _userRepository;

    public AuthController(
        IAuthService authService,
        IRefreshTokenService refreshTokenService,
        IUserRepository userRepository)
    {
        _authService = authService;
        _refreshTokenService = refreshTokenService;
        _userRepository = userRepository;
    }

    [EnableRateLimiting("LoginPolicy")]
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var result = await _authService.LoginAsync(request, HttpContext.RequestAborted);

        if (result == null)
            return Unauthorized();

        return Ok(result);
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest request)
    {
        if (string.IsNullOrEmpty(request.RefreshToken))
            return BadRequest(new { error = "Refresh token required" });

        var result = await _refreshTokenService.ValidateAndRotateAsync(request.RefreshToken, null, HttpContext.RequestAborted);
        if (result == null)
            return Unauthorized(new { error = "Invalid refresh token" });

        var user = await _userRepository.GetByIdAsync(result.Token.UserId);
        if (user == null || !user.IsActive)
            return Unauthorized();

        var accessToken = _authService.GenerateAccessToken(user.Id, user.Username, user.Role.ToString(), user.StoreId, user.FullName);

        return Ok(new RefreshResponse
        {
            AccessToken = accessToken,
            RefreshToken = result.RawToken,
            User = new UserDto
            {
                Id = user.Id,
                StoreId = user.StoreId,
                Username = user.Username,
                FullName = user.FullName,
                Role = user.Role.ToString()
            }
        });
    }

    [AllowAnonymous]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest request)
    {
        if (string.IsNullOrEmpty(request.RefreshToken))
            return BadRequest(new { error = "Refresh token required" });

        await _refreshTokenService.RevokeAsync(request.RefreshToken, HttpContext.RequestAborted);
        return Ok();
    }
}
