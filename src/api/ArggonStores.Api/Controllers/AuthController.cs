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

    // Billed against SessionRefreshPolicy, not the Login credential budget: POS hard
    // loads exchange their stored refresh token here, so sharing the login window let
    // ordinary navigation lock the staff out of signing in
    // (bug-storefront-session-budgets-lockout).
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.SessionRefresh)]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest request)
    {
        var result = await _refreshTokenService.ValidateAndRotateAsync(request.RefreshToken, null, HttpContext.RequestAborted);
        if (result == null)
            return Unauthorized(new { error = "Invalid refresh token" });

        // staff tokens always carry a UserId; customer tokens (group 2/3) have none
        // and are rejected here until the customer refresh endpoint exists
        var user = result.Token.UserId is { } userId
            ? await _userRepository.GetByIdAsync(userId)
            : null;
        if (user == null || !user.IsActive)
            return Unauthorized();

        // #928: a deactivated store's staff can't renew their session. The rotated
        // token's whole family is revoked so the client can't retry with it.
        if (user.StoreId is { } storeId && !await _storeActivityChecker.IsActiveAsync(storeId, HttpContext.RequestAborted))
        {
            await _refreshTokenService.RevokeFamilyAsync(result.RawToken, HttpContext.RequestAborted);
            return Unauthorized();
        }

        // #973 Slice 2: cashiers cannot renew when CanStaffCashierLogin is false.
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
