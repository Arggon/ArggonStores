using ArggonStores.Application.Auth;
using ArggonStores.Application.Billing;
using ArggonStores.Shared.Auth;
using System.Threading.RateLimiting;
using ArggonStores.Domain.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;

using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly IRefreshTokenService _refreshTokenService;
    private readonly IUserRepository _userRepository;
    private readonly IStoreActivityChecker _storeActivityChecker;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        IAuthService authService,
        IRefreshTokenService refreshTokenService,
        IUserRepository userRepository,
        IStoreActivityChecker storeActivityChecker,
        ILogger<AuthController> logger)
    {
        _storeActivityChecker = storeActivityChecker;
        _authService = authService;
        _refreshTokenService = refreshTokenService;
        _userRepository = userRepository;
        _logger = logger;
    }

    [EnableRateLimiting(RateLimitPolicies.Login)]
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        try
        {
            var result = await _authService.LoginAsync(request, HttpContext.RequestAborted);

            if (result == null)
                return Unauthorized();

            return Ok(result);
        }
        catch (StoreAccessDeniedException ex)
        {
            var problem = new ProblemDetails
            {
                Type = "about:blank",
                Title = ex.Code,
                Status = StatusCodes.Status403Forbidden,
            };
            problem.Extensions["code"] = ex.Code;
            return new ObjectResult(problem) { StatusCode = StatusCodes.Status403Forbidden };
        }
    }





    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.SessionRefresh)]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest request)
    {
        var result = await _refreshTokenService.ValidateAndRotateAsync(request.RefreshToken, null, HttpContext.RequestAborted);
        if (result == null)
            return Unauthorized(new { error = "Invalid refresh token" });



        var user = result.Token.UserId is { } userId
            ? await _userRepository.GetByIdAsync(userId)
            : null;
        if (user == null || !user.IsActive)
            return Unauthorized();



        if (user.StoreId is { } storeId && !await _storeActivityChecker.IsActiveAsync(storeId, HttpContext.RequestAborted))
        {
            await _refreshTokenService.RevokeFamilyAsync(result.RawToken, HttpContext.RequestAborted);
            return Unauthorized();
        }


        if (user.Role == Domain.Enums.UserRole.Cashier && user.StoreId is { } cashierStoreId)
        {
            try
            {
                await _authService.EnsureCashierLoginAllowedAsync(cashierStoreId, HttpContext.RequestAborted);
            }
            catch (StoreAccessDeniedException ex)
            {
                await _refreshTokenService.RevokeFamilyAsync(result.RawToken, HttpContext.RequestAborted);
                var problem = new ProblemDetails
                {
                    Type = "about:blank",
                    Title = ex.Code,
                    Status = StatusCodes.Status403Forbidden,
                };
                problem.Extensions["code"] = ex.Code;
                return new ObjectResult(problem) { StatusCode = StatusCodes.Status403Forbidden };
            }
        }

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
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest request)
    {
        await _refreshTokenService.RevokeAsync(request.RefreshToken, HttpContext.RequestAborted);
        return Ok();
    }
}
