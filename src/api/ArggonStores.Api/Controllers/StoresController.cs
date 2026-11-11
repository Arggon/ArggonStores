using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Api.Extensions;
using ArggonStores.Api.Filters;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Shared.Inventory;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using ArggonStores.Application.Inventory;
using ArggonStores.Application.MercadoPago;
using ArggonStores.Application.Products;
using ArggonStores.Application.Legal;
using ArggonStores.Application.Stores;
using ArggonStores.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/stores")]
[Authorize]
[RequireStore]
public class StoresController : ControllerBase
{
    private readonly IStoreService _storeService;
    private readonly IMerchantAgreementAcceptanceService _merchantAgreementAcceptance;
    private readonly IStoreProductService _storeProductService;
    private readonly IStoreInventoryService _storeInventoryService;
    private readonly IStoreProductPriceService _storeProductPriceService;
    private readonly IStockVersionService _stockVersionService;
    private readonly IStoreSettingsService _storeSettingsService;
    private readonly IMercadoPagoOAuthService _mercadoPagoOAuthService;
    private readonly IMercadoPagoOAuthStateStore _mercadoPagoOAuthStateStore;
    private readonly IOptions<MercadoPagoApplicationSettings> _mercadoPagoApplicationOptions;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<StoresController> _logger;

    public StoresController(
        IStoreService storeService,
        IMerchantAgreementAcceptanceService merchantAgreementAcceptance,
        IStoreProductService storeProductService,
        IStoreInventoryService storeInventoryService,
        IStoreProductPriceService storeProductPriceService,
        IStockVersionService stockVersionService,
        IStoreSettingsService storeSettingsService,
        IMercadoPagoOAuthService mercadoPagoOAuthService,
        IMercadoPagoOAuthStateStore mercadoPagoOAuthStateStore,
        IOptions<MercadoPagoApplicationSettings> mercadoPagoApplicationOptions,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<StoresController> logger)
    {
        _storeService = storeService;
        _merchantAgreementAcceptance = merchantAgreementAcceptance;
        _storeProductService = storeProductService;
        _storeInventoryService = storeInventoryService;
        _storeProductPriceService = storeProductPriceService;
        _stockVersionService = stockVersionService;
        _storeSettingsService = storeSettingsService;
        _mercadoPagoOAuthService = mercadoPagoOAuthService;
        _mercadoPagoOAuthStateStore = mercadoPagoOAuthStateStore;
        _mercadoPagoApplicationOptions = mercadoPagoApplicationOptions;
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    /// <summary>
    /// Lists the caller's own store only (Security #913). It used to return every tenant,
    /// inactive stores included, to any Manager.
    /// </summary>
    /// <returns>
    /// A list with exactly one item, the caller's store. The list shape is kept for client
    /// compatibility; it never holds more than one store. A caller without a store claim
    /// gets 403. A token whose store no longer exists or is inactive is rejected with 401 by the
    /// token validation (#934) before this action runs.
    /// </returns>
    /// <response code="200">A one-item list with the caller's store.</response>
    /// <response code="401">Missing or invalid token, or the caller's store is missing or inactive.</response>
    /// <response code="403">The caller is not a Manager or has no store claim.</response>
    /// <response code="404">Defensive only: the store was not found after the token check passed.</response>
    [HttpGet]
    [Authorize(Roles = "Manager")]
    [ProducesResponseType(typeof(List<StoreSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<List<StoreSummaryDto>>> GetAll()
    {
        if (User.GetStoreId() is not { } storeId)
        {
            return Forbid();
        }

        var store = await _storeService.GetSummaryByIdAsync(storeId, HttpContext.RequestAborted);
        if (store is null)
        {
            return NotFound();
        }

        return Ok(new List<StoreSummaryDto> { store });
    }

    [HttpGet("{id:guid}")]
    [RequireStore(ParameterName = "id")]
    public async Task<ActionResult<StoreDto>> GetById(Guid id)
    {
        var store = await _storeService.GetByIdAsync(id, HttpContext.RequestAborted);
        if (store is null)
            return NotFound();

        return Ok(store);
    }

    [HttpGet("{id:guid}/settings")]
    [RequireStore(ParameterName = "id")]
    public async Task<ActionResult<StoreSettingsDto>> GetSettings(Guid id)
    {
        var result = await _storeSettingsService.GetOrEnsureAsync(id, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error reading settings for store {StoreId}: {Error}", id, result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }
        return Ok(result.Value);
    }

    [HttpPut("{id:guid}/settings")]
    [Authorize(Roles = "Manager")]
    [RequireStore(ParameterName = "id")]
    public async Task<ActionResult<StoreSettingsDto>> UpdateSettings(Guid id, [FromBody] UpdateStoreSettingsRequest request)
    {
        var result = await _storeSettingsService.UpdateAsync(id, request, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error updating settings for store {StoreId}: {Error}", id, result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }
        return Ok(result.Value);
    }

    /// <summary>
    /// Prefix of the browser-binding nonce cookie for the MercadoPago OAuth flow (Security #724).
    /// The full name is <c>{prefix}{storeId:N}</c>: one cookie per store, so a second flow for
    /// another store in the same browser does not overwrite the first one's nonce. The
    /// <c>__Host-</c> prefix pins it to the API origin (Secure, Path=/, no Domain).
    /// </summary>
    internal const string MercadoPagoOAuthNonceCookiePrefix = "__Host-mp_oauth_nonce_";

    internal static string MercadoPagoOAuthNonceCookieName(Guid storeId) =>
        MercadoPagoOAuthNonceCookiePrefix + storeId.ToString("N");

    private const int MaxLoggedOAuthErrorLength = 200;

    /// <summary>
    /// Step 1 (authenticated, called by the POS with fetch): issues a one-time ticket bound to this
    /// Manager and store, valid for 60 s, and returns the API start URL (relative to the API origin).
    /// No cookie is set here: in production the POS and the API are different sites, so a cookie
    /// set on this cross-site fetch response would be blocked or partitioned by the browser.
    /// </summary>
    [HttpGet("{id:guid}/settings/mercadopago/oauth/authorize")]
    [Authorize(Roles = "Manager")]
    [RequireStore(ParameterName = "id")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    public async Task<ActionResult<MercadoPagoOAuthAuthorizationUrlDto>> GetMercadoPagoAuthorizationUrl(Guid id)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Forbid();
        }

        // Per Manager and store rate limit (Security P3); the shared policy above is per IP only.
        var ticket = await _mercadoPagoOAuthStateStore.IssueTicketAsync(id, userId, HttpContext.RequestAborted);
        if (ticket is null)
        {
            Response.Headers.RetryAfter = ((int)IMercadoPagoOAuthStateStore.IssueWindow.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Problem(
                statusCode: StatusCodes.Status429TooManyRequests,
                detail: "Demasiados intentos de conexión con Mercado Pago. Intentá nuevamente en unos minutos.");
        }

        return Ok(new MercadoPagoOAuthAuthorizationUrlDto
        {
            AuthorizationUrl = $"/api/stores/{id}/settings/mercadopago/oauth/start?ticket={Uri.EscapeDataString(ticket)}"
        });
    }

    /// <summary>
    /// Step 2 (anonymous, reached by a top-level navigation from the POS): redeems the ticket once,
    /// creates the random state, sets the per-store <c>__Host-</c> nonce cookie as a first-party
    /// response, and 302s to MercadoPago. Any failure clears that store's nonce cookie.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Security #752: before redeeming the ticket, require <c>Origin</c> and/or <c>Referer</c> to
    /// match <c>Cors:AllowedOrigins</c> (the POS / manager web origin). A cross-site or missing
    /// origin/referer start is refused so an attacker-hosted page cannot 302 a victim into a
    /// freshly minted ticket. Legitimate POS flow uses <c>window.location.assign</c> (see
    /// <c>StoreSettings.razor.cs</c>): top-level navigations typically omit <c>Origin</c> but send
    /// <c>Referer</c>, so Referer alone is enough when it matches; when both headers are present,
    /// every present candidate must match (a mismatched Origin cannot ride along with a good Referer).
    /// </para>
    /// <para>
    /// Residual risk: a ticket leaked to another browser within its 60 s, single-use window could
    /// still start a flow there if that browser also presents an allowed origin. The short TTL and
    /// single use bound it; the owner-notification follow-up (task-mp-oauth-owner-notification)
    /// covers detection.
    /// </para>
    /// </remarks>
    [HttpGet("{id:guid}/settings/mercadopago/oauth/start")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    public async Task<IActionResult> StartMercadoPagoOAuth(Guid id, [FromQuery] string? ticket)
    {
        var failureUri = AppendQuery(_mercadoPagoApplicationOptions.Value.OAuthFailureRedirectUri, "oauth", "error");
        var cookieName = MercadoPagoOAuthNonceCookieName(id);

        // #752 Reviewer: do not leak the start URL (ticket) via Referer to MercadoPago.
        Response.Headers["Referrer-Policy"] = "no-referrer";

        if (!IsAllowedOAuthStartOrigin(Request))
        {
            _logger.LogWarning(
                "MercadoPago OAuth start rejected for store {StoreId}: Origin/Referer missing or not in Cors:AllowedOrigins.",
                id);
            Response.Cookies.Delete(cookieName, BuildOAuthNonceCookieOptions(forDelete: true));
            return Redirect(failureUri);
        }

        var issued = await _mercadoPagoOAuthStateStore.StartAsync(id, ticket, HttpContext.RequestAborted);
        if (issued is null)
        {
            _logger.LogWarning("MercadoPago OAuth start rejected for store {StoreId}: ticket is invalid, expired, already used or for another store.", id);
            Response.Cookies.Delete(cookieName, BuildOAuthNonceCookieOptions(forDelete: true));
            return Redirect(failureUri);
        }

        var result = await _mercadoPagoOAuthService.GetAuthorizationUrlAsync(issued.StoreId, issued.State, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error building MercadoPago authorization URL for store {StoreId}: {Error}", id, result.FirstError.Description);
            // Burn the fresh state so it can never complete.
            await _mercadoPagoOAuthStateStore.ConsumeAsync(issued.State, _ => null, HttpContext.RequestAborted);
            Response.Cookies.Delete(cookieName, BuildOAuthNonceCookieOptions(forDelete: true));
            return Redirect(failureUri);
        }

        Response.Cookies.Append(cookieName, issued.BrowserNonce, BuildOAuthNonceCookieOptions(forDelete: false));
        return Redirect(result.Value.AuthorizationUrl);
    }

    /// <summary>Step 3 (anonymous): MercadoPago's redirect back with <c>code</c> and <c>state</c>.</summary>
    [HttpGet("settings/mercadopago/oauth/callback")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    public async Task<IActionResult> MercadoPagoOAuthCallback(
        [FromQuery] string? state,
        [FromQuery] string? code,
        [FromQuery] string? error,
        [FromQuery] string? error_description)
    {
        var redirectUri = _mercadoPagoApplicationOptions.Value.OAuthFailureRedirectUri;

        // The nonce cookie is single use. The state tells which store's cookie it is; that cookie
        // is cleared on every outcome once the state is known. Other stores' cookies are left alone.
        Guid? cookieStoreId = null;
        string? NonceFor(Guid storeId)
        {
            cookieStoreId = storeId;
            return Request.Cookies[MercadoPagoOAuthNonceCookieName(storeId)];
        }

        if (!string.IsNullOrWhiteSpace(error))
        {
            _logger.LogWarning(
                "MercadoPago OAuth callback rejected. Error: {Error}, Description: {Description}",
                SanitizeForLog(error), SanitizeForLog(error_description));
            // Burn the state too, so it cannot be reused with a code later.
            await _mercadoPagoOAuthStateStore.ConsumeAsync(state, storeId => { cookieStoreId = storeId; return null; }, HttpContext.RequestAborted);
            DeleteNonceCookie(cookieStoreId);
            return Redirect(AppendQuery(redirectUri, "oauth", "error"));
        }

        // MercadoPago echoes back the opaque `state` created at the start step.
        // It is consumed exactly once here (Security #724) and must come back in the same
        // browser that started the flow (nonce cookie). A forged, tampered, replayed or
        // expired state, or a missing or mismatched cookie, is rejected before any code exchange.
        var grant = await _mercadoPagoOAuthStateStore.ConsumeAsync(state, NonceFor, HttpContext.RequestAborted);
        DeleteNonceCookie(cookieStoreId);
        if (grant is null)
        {
            _logger.LogWarning(
                "MercadoPago OAuth callback rejected: state is invalid, expired or already used, or the browser nonce cookie is missing or wrong.");
            return Redirect(AppendQuery(redirectUri, "oauth", "error"));
        }

        var storeId = grant.StoreId;
        _logger.LogInformation(
            "MercadoPago OAuth callback accepted for store {StoreId}, initiated by user {UserId}.",
            storeId, grant.UserId);

        var result = await _mercadoPagoOAuthService.HandleAuthorizationCallbackAsync(storeId, code ?? string.Empty, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("MercadoPago OAuth callback failed for store {StoreId}: {Error}", storeId, result.FirstError.Description);
            return Redirect(AppendQuery(redirectUri, "oauth", "error"));
        }

        redirectUri = _mercadoPagoApplicationOptions.Value.OAuthSuccessRedirectUri;
        return Redirect(AppendQuery(redirectUri, "oauth", "success"));
    }

    private void DeleteNonceCookie(Guid? storeId)
    {
        if (storeId is { } id)
        {
            Response.Cookies.Delete(MercadoPagoOAuthNonceCookieName(id), BuildOAuthNonceCookieOptions(forDelete: true));
        }
    }


    /// <summary>
    /// Published Merchant Agreement + DPA version ids for signup checkboxes (#1004 / #975).
    /// Anonymous so Create Store can render the click-wrap before an account exists.
    /// PublicRead rate limit + 400 for unsupported locale (Security P3 on #1020;
    /// endpoint originated in #1009 and ships the hardening here).
    /// </summary>
    [HttpGet("agreement-versions")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    [ProducesResponseType(typeof(MerchantAgreementCurrentVersionsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MerchantAgreementCurrentVersionsDto>> GetAgreementVersions(
        [FromQuery] string? locale = null)
    {
        try
        {
            return Ok(await _merchantAgreementAcceptance.GetCurrentVersionsAsync(locale, HttpContext.RequestAborted));
        }
        catch (DomainValidationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>
    /// Whether the caller's store has accepted the currently published Terms and DPA (#1004).
    /// Product Designer (#975) uses this to gate renewal / version-bump UI.
    /// </summary>
    [HttpGet("{id:guid}/agreement-acceptance")]
    [Authorize(Roles = "Manager")]
    [RequireStore(ParameterName = "id", UniformNotFound = true)]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ProducesResponseType(typeof(MerchantAgreementAcceptanceStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MerchantAgreementAcceptanceStatusDto>> GetAgreementAcceptance(Guid id)
        => Ok(await _merchantAgreementAcceptance.GetStatusAsync(id, HttpContext.RequestAborted));

    /// <summary>
    /// Exact Merchant Agreement (Terms) text this store accepted (#1064b durable medium).
    /// Store-scoped via <see cref="RequireStoreAttribute"/> — cross-store callers get
    /// uniform 404 (#926 / Security P3), not 403.
    /// </summary>
    [HttpGet("{id:guid}/agreement-acceptance/terms")]
    [Authorize(Roles = "Manager")]
    [RequireStore(ParameterName = "id", UniformNotFound = true)]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [ProducesResponseType(typeof(MerchantAgreementAcceptedDocumentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MerchantAgreementAcceptedDocumentDto>> GetAcceptedTermsDocument(Guid id)
    {
        var doc = await _merchantAgreementAcceptance.GetAcceptedTermsDocumentAsync(id, HttpContext.RequestAborted);
        if (doc is null)
            return NotFound();
        return Ok(doc);
    }

    /// <summary>
    /// Re-accept the currently published Terms and/or DPA (version bump or renewal) (#1004).
    /// Client sends accepted=true flags only; versions are assigned server-side.
    /// </summary>
    [HttpPost("{id:guid}/agreement-acceptance")]
    [Authorize(Roles = "Manager")]
    [RequireStore(ParameterName = "id", UniformNotFound = true)]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    [StoreAccessAllow(StoreAccessAllowKind.CatalogMutate)]
    [ProducesResponseType(typeof(MerchantAgreementAcceptanceStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MerchantAgreementAcceptanceStatusDto>> AcceptAgreement(
        Guid id,
        [FromBody] AcceptMerchantAgreementDto request)
    {
        if (User.GetUserId() is not { } userId)
            return Forbid();

        // No separate Owner role exists (signup creates a Manager). Record AcceptedByRole and
        // require Terms to state that the accepting Manager declares authority to bind El Comercio.
        var role = User.IsInRole(nameof(UserRole.Manager)) ? UserRole.Manager : UserRole.Cashier;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = Request.Headers.UserAgent.ToString();
        var result = await _merchantAgreementAcceptance.AcceptCurrentAsync(
            id, userId, role, request, ip, userAgent, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Agreement acceptance rejected for store {StoreId}: {Error}", id, result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }

        return Ok(result.Value);
    }

    /// <summary>
    /// Staff lookup by subdomain. Returns the full <see cref="StoreDto"/> (including fiscal
    /// fields) only when the caller's store claim matches the resolved store (#926).
    /// Cross-tenant / unknown / inactive / not-yours all return 404 (no existence oracle).
    /// Public storefront fields: anonymous <c>GET /api/public/stores/{subdomain}</c>.
    /// </summary>
    [HttpGet("subdomain/{subdomain}")]
    [EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]
    public async Task<ActionResult<StoreDto>> GetBySubdomain(string subdomain)
    {
        var store = await _storeService.GetBySubdomainAsync(subdomain, HttpContext.RequestAborted);

        // This route has no {storeId}/{id} route value, so class [RequireStore] only proves
        // a store claim exists — it does not bind subdomain to the claim. Match here, and
        // collapse miss / inactive / not-yours into one 404 so staff cannot enumerate live
        // subdomains (403 vs 404 would be an existence oracle).
        if (store is null || User.GetStoreId() is not { } callerStoreId || callerStoreId != store.Id)
            return NotFound();

        return Ok(store);
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Register)]
    public async Task<ActionResult<RegisterStoreResponseDto>> Register([FromBody] CreateStoreDto request)
    {
        // Typed result errors only (task-api-endurecer-register-con-errores-tipados):
        // known failures carry client-safe curated copy mapped by ErrorHttpMapper.
        // No catch — an unexpected exception here goes to the global exception
        // handler, which returns a generic 500 that never echoes exception detail
        // to this anonymous endpoint.
        // #1004: IP/UA are server-captured for the append-only acceptance audit; versions are not client-supplied.
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = Request.Headers.UserAgent.ToString();
        var result = await _storeService.RegisterAsync(request, ip, userAgent, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error registering store: {Error}", result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }

        return StatusCode(201, result.Value);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Manager")]
    [RequireStore(ParameterName = "id")]
    public async Task<ActionResult<StoreDto>> Update(Guid id, [FromBody] UpdateStoreDto request)
    {
        var result = await _storeService.UpdateAsync(id, request, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error updating store {StoreId}: {Error}", id, result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }

        return Ok(result.Value);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Manager")]
    [RequireStore(ParameterName = "id")]
    public async Task<ActionResult> Delete(Guid id)
    {
        var deleted = await _storeService.DeleteAsync(id, HttpContext.RequestAborted);
        if (!deleted)
            return NotFound();

        return NoContent();
    }

    [HttpGet("{storeId:guid}/version")]
    public async Task<ActionResult> GetStockVersion(Guid storeId)
    {
        var stockVersion = await _stockVersionService.GetAsync(storeId, HttpContext.RequestAborted);
        return Ok(new { stockVersion });
    }

    [HttpGet("{storeId:guid}/products")]
    public async Task<ActionResult<List<ProductDto>>> GetProducts(Guid storeId)
    {
        var result = await _storeProductService.GetProductsAsync(storeId, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error getting products for store {StoreId}: {Error}", storeId, result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }

        return Ok(result.Value);
    }

    [HttpPost("{storeId:guid}/products")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<List<ProductDto>>> SelectProducts(Guid storeId, [FromBody] SelectProductsRequest request)
    {
        var result = await _storeProductService.SelectProductsAsync(storeId, request, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error selecting products for store {StoreId}: {Error}", storeId, result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }

        return Ok(result.Value);
    }

    [HttpDelete("{storeId:guid}/products/{productId:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult> RemoveProduct(Guid storeId, Guid productId)
    {
        var removed = await _storeProductService.RemoveProductAsync(storeId, productId, HttpContext.RequestAborted);
        if (!removed)
            return NotFound();

        return NoContent();
    }

    [HttpGet("{storeId:guid}/inventory")]
    public async Task<ActionResult<List<InventoryDto>>> GetInventory(Guid storeId)
    {
        var inventory = await _storeInventoryService.GetInventoryAsync(storeId, HttpContext.RequestAborted);
        return Ok(inventory);
    }

    [HttpGet("{storeId:guid}/inventory/{productId:guid}")]
    public async Task<ActionResult<InventoryDto>> GetInventoryItem(Guid storeId, Guid productId)
    {
        var item = await _storeInventoryService.GetInventoryItemAsync(storeId, productId, HttpContext.RequestAborted);
        if (item is null)
            return NotFound();

        return Ok(item);
    }

    [HttpPut("{storeId:guid}/inventory/{productId:guid}")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<InventoryDto>> UpdateInventory(Guid storeId, Guid productId, [FromBody] UpdateInventoryDto request)
    {
        var result = await _storeInventoryService.UpdateInventoryAsync(storeId, productId, request, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error updating inventory for store {StoreId} product {ProductId}: {Error}", storeId, productId, result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }

        return Ok(result.Value);
    }

    [HttpPut("{storeId:guid}/products/{productId:guid}/price")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<StoreProductPriceDto>> UpdateStoreProductPrice(Guid storeId, Guid productId, [FromBody] UpdateStoreProductPriceRequest request)
    {
        var userId = User.GetUserId();

        var result = await _storeProductPriceService.UpdateStoreProductPriceAsync(storeId, productId, request.Price, userId, HttpContext.RequestAborted);
        if (result.IsError)
        {
            _logger.LogWarning("Error updating price for store {StoreId} product {ProductId}: {Error}", storeId, productId, result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }

        var updated = result.Value;
        return Ok(new StoreProductPriceDto
        {
            Id = updated.Id,
            StoreId = updated.StoreId,
            ProductId = updated.ProductId,
            Price = updated.Price,
            UpdatedAt = updated.UpdatedAt
        });
    }

    [HttpGet("{storeId:guid}/products/{productId:guid}/price-history")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<List<PriceHistoryDto>>> GetPriceHistory(Guid storeId, Guid productId)
    {
        var history = await _storeProductPriceService.GetPriceHistoryAsync(storeId, productId, HttpContext.RequestAborted);
        return Ok(history);
    }


    /// <summary>
    /// Security #752: POS-origin gate for the anonymous OAuth start navigation.
    /// </summary>
    /// <remarks>
    /// Why Referer is enough for the happy path: <c>window.location.assign</c> is a top-level
    /// GET, so browsers usually omit <c>Origin</c> and send <c>Referer</c> from the manager SPA.
    /// Dev/Testing with <c>Cors:AllowAnyOrigin</c> and an empty allow-list still require a real
    /// http(s) Origin or Referer so a blank-header start is refused.
    /// </remarks>
    internal bool IsAllowedOAuthStartOrigin(HttpRequest request)
    {
        var candidates = CollectOAuthStartOriginCandidates(request);
        if (candidates.Count == 0)
        {
            return false;
        }

        var cors = _configuration.GetSection("Cors");
        var allowed = cors.GetSection("AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
        var normalizedAllowed = new HashSet<string>(
            allowed.Where(static o => !string.IsNullOrWhiteSpace(o)).Select(NormalizeOrigin),
            StringComparer.OrdinalIgnoreCase);

        if (normalizedAllowed.Count > 0)
        {
            return candidates.All(normalizedAllowed.Contains);
        }

        var allowAny = cors.GetValue("AllowAnyOrigin", false);
        if (allowAny && (_environment.IsDevelopment() || _environment.IsEnvironment("Testing")))
        {
            // Explicit list empty: still require absolute http(s) candidates (already filtered).
            return true;
        }

        return false;
    }

    /// <summary>Collects normalized Origin and Referer-authority candidates from the request.</summary>
    internal static List<string> CollectOAuthStartOriginCandidates(HttpRequest request)
    {
        var candidates = new List<string>(2);
        var originHeader = request.Headers.Origin.ToString();
        if (TryNormalizeHttpOrigin(originHeader, out var fromOrigin))
        {
            candidates.Add(fromOrigin);
        }

        var refererHeader = request.Headers.Referer.ToString();
        if (!string.IsNullOrWhiteSpace(refererHeader)
            && Uri.TryCreate(refererHeader, UriKind.Absolute, out var referer)
            && (referer.Scheme == Uri.UriSchemeHttp || referer.Scheme == Uri.UriSchemeHttps))
        {
            candidates.Add(NormalizeOrigin(referer.GetLeftPart(UriPartial.Authority)));
        }

        return candidates;
    }

    private static bool TryNormalizeHttpOrigin(string? value, out string origin)
    {
        origin = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        origin = NormalizeOrigin(uri.GetLeftPart(UriPartial.Authority));
        return true;
    }

    private static string NormalizeOrigin(string origin) => origin.Trim().TrimEnd('/');

    private CookieOptions BuildOAuthNonceCookieOptions(bool forDelete) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax, // set on a top-level navigation; MP returns with a top-level GET redirect
        Path = "/",
        IsEssential = true,
        MaxAge = forDelete ? null : IMercadoPagoOAuthStateStore.Lifetime
    };

    /// <summary>Strips control characters and caps length of provider-supplied query text before logging.</summary>
    internal static string? SanitizeForLog(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var trimmed = value.Length > MaxLoggedOAuthErrorLength ? value[..MaxLoggedOAuthErrorLength] : value;
        return string.Create(trimmed.Length, trimmed, (span, src) =>
        {
            for (var i = 0; i < src.Length; i++)
            {
                span[i] = char.IsControl(src[i]) || char.GetUnicodeCategory(src[i]) is System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator ? '_' : src[i];
            }
        });
    }

    private static string AppendQuery(string uri, string key, string value)
    {
        var separator = uri.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return $"{uri}{separator}{key}={Uri.EscapeDataString(value)}";
    }
}
