using System.Text.Json;
using ArggonStores.Api.Auth;
using ArggonStores.Application.Auth;
using ArggonStores.Domain.Configuration;
using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Payment;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using ErrorOr;

using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/account")]
public class AccountController : ControllerBase
{
    public const string AntiforgeryHeaderName = "X-CSRF-TOKEN";

    private readonly ICustomerAccountService _accountService;
    private readonly IRefreshTokenService _refreshTokenService;
    private readonly ITokenGenerator _tokenGenerator;
    private readonly IAntiforgery _antiforgery;
    private readonly CustomerSessionCookieOptions _cookieOptions;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        ICustomerAccountService accountService,
        IRefreshTokenService refreshTokenService,
        ITokenGenerator tokenGenerator,
        IAntiforgery antiforgery,
        IOptions<CustomerSessionCookieOptions> cookieOptions,
        IConfiguration configuration,
        ILogger<AccountController> logger)
    {
        _accountService = accountService;
        _refreshTokenService = refreshTokenService;
        _tokenGenerator = tokenGenerator;
        _antiforgery = antiforgery;
        _cookieOptions = cookieOptions.Value;
        _configuration = configuration;
        _logger = logger;
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Register)]
    [ValidateCustomerAntiforgery]
    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] CustomerRegisterRequest request)
    {
        var result = await _accountService.RegisterAsync(
            request,
            ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
            userAgent: Request.Headers.UserAgent.ToString(),
            cancellationToken: HttpContext.RequestAborted);
        return ToAuthResult(result);
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ValidateCustomerAntiforgery]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] CustomerLoginRequest request)
    {
        var result = await _accountService.LoginAsync(request, cancellationToken: HttpContext.RequestAborted);
        return ToAuthResult(result);
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Antiforgery)]
    [HttpGet("antiforgery/token")]
    public IActionResult GetAntiforgeryToken()
    {
        var tokens = _antiforgery.GetAndStoreTokens(HttpContext);
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
        return Ok(new AntiforgeryTokenResponse
        {
            Token = tokens.RequestToken ?? string.Empty,
            HeaderName = AntiforgeryHeaderName
        });
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.SessionRefresh)]
    [ValidateCustomerAntiforgery]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] CustomerRefreshRequest? request)
    {
        var rawToken = Request.Cookies[_cookieOptions.CookieName];
        if (string.IsNullOrWhiteSpace(rawToken))
            rawToken = request?.RefreshToken;

        if (string.IsNullOrWhiteSpace(rawToken))
            return Unauthorized(new { error = "Invalid refresh token" });

        var result = await RefreshSessionAsync(rawToken, HttpContext.RequestAborted);
        if (result == null)
        {
            DeleteSessionCookie();
            return Unauthorized(new { error = "Invalid refresh token" });
        }

        SetSessionCookie(result.Value.RawToken);
        return Ok(new CustomerRefreshResponse
        {
            AccessToken = result.Value.AccessToken,
            Customer = result.Value.Customer
        });
    }

    [Authorize(Policy = "Customer")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ValidateCustomerAntiforgery]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        var refreshToken = Request.Cookies[_cookieOptions.CookieName];
        if (!string.IsNullOrWhiteSpace(refreshToken))
            await _accountService.LogoutAsync(refreshToken, HttpContext.RequestAborted);

        DeleteSessionCookie();
        return Ok();
    }

    [Authorize(Policy = "Customer")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        if (CurrentCustomerId() is not { } customerId)
            return Unauthorized(new { error = "Invalid customer session." });

        var result = await _accountService.GetProfileAsync(customerId, HttpContext.RequestAborted);
        return ToResult(result);
    }

    [Authorize(Policy = "Customer")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [HttpGet("me/export")]
    public async Task<IActionResult> ExportMyData(CancellationToken cancellationToken)
    {
        if (CurrentCustomerId() is not { } customerId)
            return Unauthorized(new { error = "Invalid customer session." });

        var result = await _accountService.ExportDataAsync(customerId, cancellationToken);
        if (result.IsError)
            return MapError(result.FirstError);

        var payload = JsonSerializer.SerializeToUtf8Bytes(
            result.Value,
            new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
        return File(payload, "application/json", $"arggonstores-mis-datos-{customerId:N}.json");
    }

    [Authorize(Policy = "Customer")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ValidateCustomerAntiforgery]
    [HttpDelete("me")]
    public async Task<IActionResult> DeleteMyAccount([FromBody] CustomerDeleteAccountRequest request, CancellationToken cancellationToken)
    {
        if (CurrentCustomerId() is not { } customerId)
            return Unauthorized(new { error = "Invalid customer session." });

        var result = await _accountService.DeleteAccountAsync(customerId, request, cancellationToken);
        if (result.IsError)
            return MapError(result.FirstError);

        DeleteSessionCookie();
        return NoContent();
    }

    [Authorize(Policy = "Customer")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ValidateCustomerAntiforgery]
    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile([FromBody] CustomerProfileUpdateRequest request)
    {
        if (CurrentCustomerId() is not { } customerId)
            return Unauthorized(new { error = "Invalid customer session." });

        var result = await _accountService.UpdateProfileAsync(customerId, request, HttpContext.RequestAborted);
        return ToResult(result);
    }


    [Authorize(Policy = "Customer")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ValidateCustomerAntiforgery]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] CustomerChangePasswordRequest request)
    {
        if (CurrentCustomerId() is not { } customerId)
            return Unauthorized(new { error = "Invalid customer session." });

        var currentRefreshToken = Request.Cookies[_cookieOptions.CookieName];
        var result = await _accountService.ChangePasswordAsync(customerId, request, currentRefreshToken, HttpContext.RequestAborted);
        if (result.IsError)
            return MapError(result.FirstError);

        return Ok(new CustomerMessageResponse { Message = "Password updated." });
    }


    [Authorize(Policy = "Customer")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [HttpGet("addresses")]
    public async Task<IActionResult> GetAddresses()
    {
        if (CurrentCustomerId() is not { } customerId)
            return Unauthorized(new { error = "Invalid customer session." });

        var result = await _accountService.GetAddressesAsync(customerId, HttpContext.RequestAborted);
        return ToResult(result);
    }

    [Authorize(Policy = "Customer")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ValidateCustomerAntiforgery]
    [HttpPost("addresses")]
    public async Task<IActionResult> CreateAddress([FromBody] CustomerAddressRequest request)
    {
        if (CurrentCustomerId() is not { } customerId)
            return Unauthorized(new { error = "Invalid customer session." });

        var result = await _accountService.CreateAddressAsync(customerId, request, HttpContext.RequestAborted);
        return ToCreatedResult(result, nameof(GetAddresses));
    }

    [Authorize(Policy = "Customer")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ValidateCustomerAntiforgery]
    [HttpPut("addresses/{id:guid}")]
    public async Task<IActionResult> UpdateAddress(Guid id, [FromBody] CustomerAddressRequest request)
    {
        if (CurrentCustomerId() is not { } customerId)
            return Unauthorized(new { error = "Invalid customer session." });

        var result = await _accountService.UpdateAddressAsync(customerId, id, request, HttpContext.RequestAborted);
        return ToResult(result);
    }

    [Authorize(Policy = "Customer")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ValidateCustomerAntiforgery]
    [HttpDelete("addresses/{id:guid}")]
    public async Task<IActionResult> DeleteAddress(Guid id)
    {
        if (CurrentCustomerId() is not { } customerId)
            return Unauthorized(new { error = "Invalid customer session." });

        var result = await _accountService.DeleteAddressAsync(customerId, id, HttpContext.RequestAborted);
        return ToResult(result);
    }

    [Authorize(Policy = "Customer")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ValidateCustomerAntiforgery]
    [HttpPut("addresses/{id:guid}/default")]
    public async Task<IActionResult> SetDefaultAddress(Guid id)
    {
        if (CurrentCustomerId() is not { } customerId)
            return Unauthorized(new { error = "Invalid customer session." });

        var result = await _accountService.SetDefaultAddressAsync(customerId, id, HttpContext.RequestAborted);
        return ToResult(result);
    }


    [Authorize(Policy = "Customer")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [HttpGet("orders")]
    public async Task<IActionResult> GetOrders([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        if (CurrentCustomerId() is not { } customerId)
            return Unauthorized(new { error = "Invalid customer session." });

        var result = await _accountService.GetOrdersAsync(customerId, page, pageSize, HttpContext.RequestAborted);
        return ToResult(result);
    }

    [Authorize(Policy = "Customer")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [HttpGet("orders/{orderId:guid}")]
    public async Task<IActionResult> GetOrderDetail(Guid orderId)
    {
        if (CurrentCustomerId() is not { } customerId)
            return Unauthorized(new { error = "Invalid customer session." });

        var result = await _accountService.GetOrderDetailAsync(customerId, orderId, HttpContext.RequestAborted);
        return ToResult(result);
    }

    [Authorize(Policy = "Customer")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ValidateCustomerAntiforgery]
    [HttpPost("orders/{orderId:guid}/payment-preference")]
    public async Task<IActionResult> CreateOrderPaymentPreference(Guid orderId)
    {
        if (CurrentCustomerId() is not { } customerId)
            return Unauthorized(new { error = "Invalid customer session." });

        var result = await _accountService.CreateOrderPaymentPreferenceAsync(customerId, orderId, HttpContext.RequestAborted);
        return ToResult(result);
    }

    private Guid? CurrentCustomerId()
    {
        return Guid.TryParse(User.FindFirst(CustomClaims.UserId)?.Value, out var customerId)
            && customerId != Guid.Empty
            ? customerId
            : null;
    }

    private async Task<(string RawToken, string AccessToken, CustomerDto Customer)?> RefreshSessionAsync(
        string rawToken, CancellationToken cancellationToken)
    {
        var rotated = await _refreshTokenService.ValidateAndRotateAsync(rawToken, null, cancellationToken);
        if (rotated == null)
            return null;

        if (rotated.Token.CustomerId is not { } customerId || rotated.Token.SubjectType != Domain.Enums.RefreshTokenSubjectType.Customer)
            return null;

        var profile = await _accountService.GetProfileAsync(customerId, cancellationToken);
        if (profile.IsError)
            return null;

        var customer = profile.Value;
        var accessToken = _tokenGenerator.GenerateCustomerAccessToken(customer.Id, customer.Email, customer.FullName);
        return (rotated.RawToken, accessToken, customer);
    }

    private IActionResult ToAuthResult(ErrorOr<CustomerAuthResult> result)
    {
        if (result.IsError)
            return MapError(result.FirstError);

        var auth = result.Value;
        SetSessionCookie(auth.RawRefreshToken);

        return Ok(new CustomerAuthResponse
        {
            AccessToken = auth.AccessToken,
            Customer = auth.Customer
        });
    }

    private IActionResult ToResult(ErrorOr<CustomerDto> result)
    {
        if (result.IsError)
            return MapError(result.FirstError);

        return Ok(result.Value);
    }

    private IActionResult ToResult(ErrorOr<IReadOnlyList<CustomerAddressDto>> result)
    {
        if (result.IsError)
            return MapError(result.FirstError);

        return Ok(result.Value);
    }

    private IActionResult ToResult(ErrorOr<CustomerAddressDto> result)
    {
        if (result.IsError)
            return MapError(result.FirstError);

        return Ok(result.Value);
    }

    private IActionResult ToResult(ErrorOr<PaginatedResponse<CustomerOrderDto>> result)
    {
        if (result.IsError)
            return MapError(result.FirstError);

        return Ok(result.Value);
    }

    private IActionResult ToResult(ErrorOr<CustomerOrderDetailDto> result)
    {
        if (result.IsError)
            return MapError(result.FirstError);

        return Ok(result.Value);
    }

    private IActionResult ToResult(ErrorOr<PaymentPreferenceResponse> result)
    {
        if (result.IsError)
            return MapError(result.FirstError);

        return Ok(result.Value);
    }

    private IActionResult ToResult(ErrorOr<Success> result)
    {
        if (result.IsError)
            return MapError(result.FirstError);

        return Ok(new CustomerMessageResponse { Message = "OK" });
    }

    private IActionResult ToCreatedResult(ErrorOr<CustomerAddressDto> result, string actionName)
    {
        if (result.IsError)
            return MapError(result.FirstError);

        return CreatedAtAction(actionName, result.Value);
    }

    private IActionResult MapError(Error error)
    {
        return error.Type switch
        {
            ErrorType.Validation => BadRequest(new { error = error.Description }),
            ErrorType.NotFound => NotFound(new { error = error.Description }),
            ErrorType.Conflict => Conflict(new { error = error.Description }),
            ErrorType.Unauthorized => Unauthorized(new { error = error.Description }),
            ErrorType.Failure => Unauthorized(new { error = error.Description }),
            _ => BadRequest(new { error = error.Description })
        };
    }

    private CookieOptions BuildCookieOptions(bool forDelete)
    {
        var options = new CookieOptions
        {
            HttpOnly = !forDelete && _cookieOptions.HttpOnly,
            Secure = _cookieOptions.Secure,
            SameSite = _cookieOptions.SameSite,
            Path = CustomerSessionCookieOptions.CookiePath
        };

        if (!forDelete)
        {
            var expiryDays = _configuration.GetValue("Jwt:RefreshTokenExpiryDays", 7);
            options.IsEssential = true;
            options.MaxAge = TimeSpan.FromDays(expiryDays);
        }

        var parentDomain = _cookieOptions.ParentDomain;
        if (!string.IsNullOrWhiteSpace(parentDomain)
            && !parentDomain.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            options.Domain = parentDomain.StartsWith('.') ? parentDomain : $".{parentDomain}";
        }

        return options;
    }

    private void SetSessionCookie(string rawRefreshToken)
    {
        Response.Cookies.Append(_cookieOptions.CookieName, rawRefreshToken, BuildCookieOptions(forDelete: false));
        Response.Cookies.Append(AccountCookies.SessionHint, "1", BuildSessionHintCookieOptions(forDelete: false));
    }

    private void DeleteSessionCookie()
    {
        Response.Cookies.Delete(_cookieOptions.CookieName, BuildCookieOptions(forDelete: true));
        Response.Cookies.Delete(AccountCookies.SessionHint, BuildSessionHintCookieOptions(forDelete: true));
    }

    private CookieOptions BuildSessionHintCookieOptions(bool forDelete)
    {
        var options = BuildCookieOptions(forDelete);
        options.Path = "/";
        options.HttpOnly = false;
        return options;
    }
}
