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

/// <summary>
/// Customer (shopper) account endpoints. Transport differs from the staff
/// <see cref="AuthController"/>: the refresh token is delivered in an HttpOnly
/// parent-domain cookie (design D3/D4) and the short-lived access JWT is returned in
/// the response body for the WASM client to hold in memory. Mutations are protected
/// with ASP.NET Core antiforgery (design D5).
/// </summary>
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
        var result = await _accountService.RegisterAsync(request, cancellationToken: HttpContext.RequestAborted);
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

    /// <summary>
    /// Issues an antiforgery token (cookie + response token pair). The WASM client calls
    /// this before any /api/account mutation and echoes the token in the
    /// <see cref="AntiforgeryHeaderName"/> header (double-submit pattern, design D5).
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Antiforgery)]
    [HttpGet("antiforgery/token")]
    public IActionResult GetAntiforgeryToken()
    {
        var tokens = _antiforgery.GetAndStoreTokens(HttpContext);
        // The response carries a fresh token+cookie pair; it must never be cached
        // by intermediaries or the browser (task-issue-9).
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
        return Ok(new AntiforgeryTokenResponse
        {
            Token = tokens.RequestToken ?? string.Empty,
            HeaderName = AntiforgeryHeaderName
        });
    }

    /// <summary>
    /// Refreshes the customer session. The refresh token is read from the HttpOnly session
    /// cookie; a body value is accepted as fallback for non-cookie clients. Rotates the
    /// token (reuse detection revokes the family) and re-issues the cookie.
    /// </summary>
    /// <remarks>
    /// Billed against <see cref="RateLimitPolicies.SessionRefresh"/>, not the Login
    /// credential budget: this endpoint fires on every storefront hard load, so sharing
    /// the login window let ordinary browsing lock a shopper out of signing in
    /// (bug-storefront-session-budgets-lockout).
    /// </remarks>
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

    /// <summary>
    /// Right of access (Ley 25.326 arts. 14-15, #742): full JSON export of the shopper's
    /// account, saved addresses and order history. Read-only, no PII in logs.
    /// </summary>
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

    /// <summary>
    /// Right of suppression (Ley 25.326 art. 16, #742): anonymizes the account after
    /// password + email confirmation, blocks while orders are in flight and revokes every
    /// session. The financial order data stays in anonymized form for legal retention.
    /// </summary>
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

    // NOTE: the self-service password-reset endpoints (password-reset/request and
    // password-reset/confirm) are RETIRED — reset tokens were generated and persisted
    // but never delivered because no email/notification layer exists (broken UX).
    // The decision and the comeback path are recorded in
    // task-password-reset-tokens-are-never-delivered-no-email-layer and
    // spec-customer-accounts-041 (Password reset requirement, DEFERRED). The token
    // entity/persistence infra (Customer.PasswordResetTokenHash + columns) is kept
    // for historical data and future reuse. Customers change passwords while
    // authenticated via change-password.

    /// <summary>
    /// Authenticated password change (spec customer-profile-pages): verifies the current
    /// password, sets the new one and signs out the other sessions. The initiating
    /// session (identified by its refresh cookie) stays signed in.
    /// </summary>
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

    // ── Saved addresses (openspec add-customer-checkout-profile, design D2) ──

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

    // ── Cross-store order history (design D4): always scoped to the session customer ──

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

    /// <summary>
    /// Full detail of one of the session customer's own orders (order detail page,
    /// spec-customer-order-detail-pay-145). Ownership is enforced in the service —
    /// another customer's (or unknown) order id is a plain 404.
    /// </summary>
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

    /// <summary>
    /// Pay-now for one of the session customer's own pending orders
    /// (spec-customer-order-detail-pay-145): returns the MercadoPago init_point the
    /// client must allowlist and navigate to. Unlike the anonymous storefront
    /// endpoint this needs no device-local order token — the session customer id
    /// proves ownership. Antiforgery applies like every account mutation.
    /// </summary>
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

    /// <summary>
    /// Resolves the customer id from the bearer token. Returns null (→ 401) when the
    /// UserId claim is missing or malformed instead of throwing.
    /// </summary>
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

        // Subject separation (design D6): only customer refresh tokens may renew a customer session.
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

        // The refresh token travels only in the HttpOnly cookie (design D4); it is never
        // serialized into the response body (see CustomerAuthResult).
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
            // Login failures (invalid credentials / lockout) must read as 401, not 400.
            ErrorType.Failure => Unauthorized(new { error = error.Description }),
            _ => BadRequest(new { error = error.Description })
        };
    }

    /// <summary>
    /// Builds the session cookie options shared by set and delete so both use identical
    /// name/path/domain attributes — a delete only removes the cookie when every
    /// attribute matches how it was written.
    /// </summary>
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
            // Single source of truth: the cookie lives exactly as long as the refresh
            // tokens it carries (Jwt:RefreshTokenExpiryDays) — no duplicated constant.
            var expiryDays = _configuration.GetValue("Jwt:RefreshTokenExpiryDays", 7);
            options.IsEssential = true;
            options.MaxAge = TimeSpan.FromDays(expiryDays);
        }

        // Parent-domain cookie (design D3): explicit Domain shares the session across all
        // storefront subdomains. Omitted when unset or localhost (host-only cookie).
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
        // Session hint: written and cleared with the session cookie, same domain and
        // lifetime, so the two cannot disagree. It carries no credential and exists so
        // the WASM client can skip the refresh exchange for guests.
        Response.Cookies.Append(AccountCookies.SessionHint, "1", BuildSessionHintCookieOptions(forDelete: false));
    }

    private void DeleteSessionCookie()
    {
        Response.Cookies.Delete(_cookieOptions.CookieName, BuildCookieOptions(forDelete: true));
        Response.Cookies.Delete(AccountCookies.SessionHint, BuildSessionHintCookieOptions(forDelete: true));
    }

    /// <summary>
    /// Options for the non-secret session hint cookie: it mirrors the session cookie's
    /// domain/secure/samesite/lifetime but is NOT HttpOnly (the WASM client reads it via
    /// <c>document.cookie</c>) and is scoped to <c>/</c> — a path-scoped cookie is
    /// invisible to scripts on pages outside that path, and the storefront pages live
    /// outside <c>/api/account</c>.
    /// </summary>
    private CookieOptions BuildSessionHintCookieOptions(bool forDelete)
    {
        var options = BuildCookieOptions(forDelete);
        options.Path = "/";
        options.HttpOnly = false;
        return options;
    }
}
