using ArggonStores.Api.Extensions;
using ArggonStores.Api.Middleware;
using ArggonStores.Api.Filters;
using ArggonStores.Application.Cart;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Sales;
using ArggonStores.Shared.Store;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Payments;
using ArggonStores.Application.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Configuration;
using ErrorOr;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.RateLimiting;

using ArggonStores.Api.RateLimiting;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/storefront")]
public class StorefrontController : ControllerBase
{
    private const string AnonymousCartError = "The cart could not be processed.";
    private const string AnonymousOrderError = "The order could not be created. Please review your cart and try again.";
    private const string AnonymousPaymentPreferenceError = "The payment preference could not be created. Please try again later.";

    private readonly IStorefrontProductService _productService;
    private readonly ICartService _cartService;
    private readonly IOrderService _orderService;
    private readonly IPaymentService _paymentService;
    private readonly IStoreService _storeService;
    private readonly IStoreSettingsService _storeSettingsService;
    private readonly IStoreMercadoPagoResolver _mercadoPagoResolver;
    private readonly ITenantContext _tenantContext;
    private readonly ILogger<StorefrontController> _logger;

    public StorefrontController(
        IStorefrontProductService productService,
        ICartService cartService,
        IOrderService orderService,
        IPaymentService paymentService,
        IStoreService storeService,
        IStoreSettingsService storeSettingsService,
        IStoreMercadoPagoResolver mercadoPagoResolver,
        ITenantContext tenantContext,
        ILogger<StorefrontController> logger)
    {
        _productService = productService;
        _cartService = cartService;
        _orderService = orderService;
        _paymentService = paymentService;
        _storeService = storeService;
        _storeSettingsService = storeSettingsService;
        _mercadoPagoResolver = mercadoPagoResolver;
        _tenantContext = tenantContext;
        _logger = logger;
    }

    [HttpGet("products")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    [OutputCache(PolicyName = CachePolicies.PublicRead)]
    [ResponseCache(CacheProfileName = CachePolicies.PublicRead)]
    [CacheSuccessfulResponsesOnly]
    public async Task<ActionResult<PaginatedResponse<StorefrontProductDto>>> GetProducts(
        [FromQuery] string? subdomain = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 24,
        [FromQuery] Guid? categoryId = null)
    {
        var (storeId, _, error) = await ResolveRequiredStoreAsync(subdomain);
        if (error is not null)
        {
            return error;
        }

        var result = await _productService.GetProductsAsync(search, page, pageSize, categoryId, storeId!.Value, HttpContext.RequestAborted);

        return Ok(result);
    }

    [HttpGet("products/{id:guid}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    public async Task<ActionResult<StorefrontProductDto>> GetProductById(Guid id, [FromQuery] string? subdomain = null)
    {
        var (storeId, _, storeError) = await ResolveRequiredStoreAsync(subdomain);
        if (storeError is not null)
        {
            return storeError;
        }

        var product = await _productService.GetProductByIdAsync(id, storeId!.Value, HttpContext.RequestAborted);
        return product is null ? NotFound() : Ok(product);
    }

    [HttpGet("categories")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    [OutputCache(PolicyName = CachePolicies.PublicRead)]
    [ResponseCache(CacheProfileName = CachePolicies.PublicRead)]
    [CacheSuccessfulResponsesOnly]
    public async Task<ActionResult<List<StorefrontCategoryDto>>> GetCategories([FromQuery] string subdomain)
    {
        var (storeId, _, error) = await ResolveRequiredStoreAsync(subdomain);
        if (error is not null)
        {
            return error;
        }

        var categories = await _productService.GetCategoriesAsync(storeId!.Value, HttpContext.RequestAborted);
        return Ok(categories);
    }

    [HttpGet("carts/{id:guid}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    public async Task<ActionResult<PublicCartDto>> GetCartById(Guid id, [FromQuery] string subdomain)
    {
        var (storeId, normalizedSubdomain, error) = await ResolveRequiredStoreAsync(subdomain);
        if (error is not null)
        {
            return error;
        }

        var cart = await _cartService.GetCartByIdAsync(id, storeId!.Value, HttpContext.RequestAborted);
        if (cart is null)
        {
            return NotFound();
        }

        var publicCart = new PublicCartDto
        {
            Id = cart.Id,
            SubTotal = cart.SubTotal,
            TaxTotal = cart.TaxTotal,
            Total = cart.Total,
            CreatedAt = cart.CreatedAt,
            UpdatedAt = cart.UpdatedAt,
            Items = cart.Items
        };

        return Ok(publicCart);
    }

    [HttpPost("carts")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<ActionResult<PublicCartDto>> UpsertCart(
            [FromBody] CreateOrUpdateCartRequest request,
            [FromQuery] string subdomain)
    {
        var (storeId, normalizedSubdomain, error) = await ResolveRequiredStoreAsync(subdomain);
        if (error is not null)
        {
            return error;
        }

        var result = await _cartService.UpsertCartAsync(request, storeId!.Value, HttpContext.RequestAborted);

        if (result.IsError)
        {
            _logger.LogWarning("Error upserting cart for subdomain {Subdomain}: {Error}", subdomain, result.FirstError.Description);
            return this.ToActionResult(result.FirstError);
        }

        var cartResult = result.Value;

        if (!cartResult.Found || cartResult.Cart is null)
        {
            return NotFound();
        }

        var publicCart = new PublicCartDto
        {
            Id = cartResult.Cart.Id,
            SubTotal = cartResult.Cart.SubTotal,
            TaxTotal = cartResult.Cart.TaxTotal,
            Total = cartResult.Cart.Total,
            CreatedAt = cartResult.Cart.CreatedAt,
            UpdatedAt = cartResult.Cart.UpdatedAt,
            Items = cartResult.Cart.Items
        };

        return cartResult.Created
            ? CreatedAtAction(nameof(GetCartById), new { id = publicCart.Id, subdomain = normalizedSubdomain }, publicCart)
            : Ok(publicCart);
    }

    [HttpDelete("carts/{id:guid}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Cart)]
    public async Task<ActionResult> DeleteCart(Guid id, [FromQuery] string subdomain)
    {
        try
        {
            var (storeId, _, error) = await ResolveRequiredStoreAsync(subdomain);
            if (error is not null)
            {
                return error;
            }

            var deleted = await _cartService.DeleteCartAsync(id, storeId!.Value, HttpContext.RequestAborted);
            return deleted ? NoContent() : NotFound();
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error deleting cart {CartId}", id);
            return BadRequest(AnonymousCartError);
        }
    }

    private Guid? TryGetCustomerId()
    {
        if (User.FindFirst(CustomClaims.SubjectType)?.Value != CustomClaims.CustomerSubjectType)
        {
            return null;
        }

        return Guid.TryParse(User.FindFirst(CustomClaims.UserId)?.Value, out var customerId) && customerId != Guid.Empty
            ? customerId
            : null;
    }

    private bool IsFailedBearerAuthentication()
    {
        var authorization = Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(authorization))
        {
            return false;
        }

        var scheme = authorization.Split(' ', 2)[0];
        if (!string.Equals(scheme, "Bearer", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return User.Identity?.IsAuthenticated != true;
    }

    private async Task<(Guid? StoreId, string? NormalizedSubdomain, ActionResult? Error)> ResolveRequiredStoreAsync(string? subdomain)
    {
        if (string.IsNullOrWhiteSpace(subdomain))
        {
            return (null, null, BadRequest("Subdomain is required."));
        }

        var normalizedSubdomain = subdomain.Trim().ToLower();

        if (_tenantContext.HasStore)
        {
            var fromMiddleware = HttpContext.Items[TenantContextMiddleware.NormalizedSubdomainItemKey] as string;
            if (fromMiddleware is not null
                && !string.Equals(fromMiddleware, normalizedSubdomain, StringComparison.Ordinal))
            {
                return (null, null, BadRequest("Subdomain does not match the resolved storefront tenant."));
            }

            return (_tenantContext.StoreId, fromMiddleware ?? normalizedSubdomain, null);
        }

        var lookedUp = HttpContext.Items[TenantContextMiddleware.StorefrontLookupSubdomainItemKey] as string;
        if (lookedUp is not null
            && string.Equals(lookedUp, normalizedSubdomain, StringComparison.Ordinal))
        {
            return (null, null, NotFound("Store not found."));
        }

        var store = await _storeService.GetBySubdomainAsync(normalizedSubdomain, HttpContext.RequestAborted);

        if (store is null || !store.IsActive)
        {
            return (null, null, NotFound("Store not found."));
        }

        return (store.Id, normalizedSubdomain, null);
    }

    [HttpPost("orders")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Order)]
    public async Task<ActionResult<AnonymousOrderResponseDto>> CreateOrder([FromBody] CreateOrderRequest request, [FromQuery] string subdomain)
    {
        try
        {
            if (IsFailedBearerAuthentication())
            {
                _logger.LogInformation(
                    "Rejected storefront order for subdomain {Subdomain}: the presented bearer failed authentication",
                    subdomain);
                return Unauthorized();
            }

            var (storeId, _, error) = await ResolveRequiredStoreAsync(subdomain);
            if (error is not null)
            {
                return error;
            }

            if (string.Equals(request.FulfillmentMethod, FulfillmentMethod.Delivery.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                var settings = await _storeSettingsService.GetAsync(storeId!.Value, HttpContext.RequestAborted);
                if (settings is { DeliveryEnabled: false })
                {
                    _logger.LogInformation(
                        "Rejected Delivery order for delivery-disabled store {StoreId}",
                        storeId);
                    return BadRequest(AnonymousOrderError);
                }
            }

            var order = await _orderService.CreateOrderAsync(
                request,
                storeId!.Value,
                TryGetCustomerId(),
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                Request.Headers.UserAgent.ToString(),
                HttpContext.RequestAborted);

            var response = new AnonymousOrderResponseDto
            {
                Id = order.Id,
                OrderToken = order.OrderToken,
                Status = order.Status,
                PaymentStatus = order.PaymentStatus,
                Total = order.Total,
                CreatedAt = order.CreatedAt,
                PaymentMethod = order.PaymentMethod.ToString()
            };

            return CreatedAtAction(nameof(GetOrderById), new { id = response.Id }, response);
        }
        catch (DataTransferConsentRequiredException ex)
        {
            _logger.LogInformation(
                "Rejected storefront order for subdomain {Subdomain}: the data transfer consent is missing or outdated ({Code})",
                subdomain,
                ex.Code);
            return this.ToActionResult(Error.Validation(
                ex.Code,
                ex.Message,
                new Dictionary<string, object> { [CartErrorCodes.CodeKey] = ex.Code }));
        }
        catch (CartNotFoundException ex)
        {
            _logger.LogWarning(ex, "Cart not found creating order for subdomain {Subdomain}", subdomain);
            return NotFound();
        }
        catch (CartConcurrencyException ex)
        {
            _logger.LogWarning(ex, "Cart changed concurrently while creating order for subdomain {Subdomain}", subdomain);
            return Conflict(AnonymousOrderError);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error creating order for subdomain {Subdomain}", subdomain);
            return BadRequest(AnonymousOrderError);
        }
    }

    [HttpGet("orders/{id:guid}")]
    [Authorize(Roles = "Manager,Cashier")]
    public async Task<ActionResult<EcommerceOrderDto>> GetOrderById(Guid id)
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();
        var order = await _orderService.GetOrderByIdAsync(id, storeId, HttpContext.RequestAborted);
        return order is null ? NotFound() : Ok(order);
    }

    [HttpGet("orders/status")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    public async Task<ActionResult<PublicOrderDto>> GetOrderStatus()
    {
        var token = Request.Headers["X-Order-Token"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(token))
        {
            return BadRequest("X-Order-Token header is required.");
        }

        var orderEntity = await _orderService.GetOrderEntityByTokenAsync(token, HttpContext.RequestAborted);
        if (orderEntity is null)
        {
            return NotFound();
        }

        var order = await _orderService.GetOrderByTokenAsync(token, HttpContext.RequestAborted);
        if (order is null)
        {
            return NotFound();
        }

        bool paymentInReview;
        using (_tenantContext.RunAs(orderEntity.StoreId, "storefront-order-status-payment-review"))
        {
            paymentInReview = await _paymentService.HasPaymentInReviewAsync(
                order.Id, orderEntity.StoreId, HttpContext.RequestAborted);
        }

        var publicOrder = new PublicOrderDto
        {
            Id = order.Id,
            Status = order.Status,
            PaymentStatus = order.PaymentStatus,
            Total = order.Total,
            CreatedAt = order.CreatedAt,
            PaidAt = order.PaidAt,
            Items = order.Items,
            PaymentInReview = paymentInReview
        };

        return Ok(publicOrder);
    }

    [HttpPost("orders/{orderId:guid}/payment-preference")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.StorefrontPaymentPreference)]
    public async Task<ActionResult<PaymentPreferenceResponse>> CreatePaymentPreference(Guid orderId)
    {
        var token = Request.Headers["X-Order-Token"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(token))
        {
            return BadRequest("Valid X-Order-Token header is required.");
        }

        var storeId = await _orderService.ResolveStoreIdByOrderTokenAsync(token, HttpContext.RequestAborted);
        if (storeId is null)
        {
            return BadRequest("Valid X-Order-Token header is required.");
        }

        using (_tenantContext.RunAs(storeId.Value, "storefront-payment-preference"))
        {
            var order = await _orderService.GetOrderEntityByTokenAsync(token, HttpContext.RequestAborted);

            if (order is null)
            {
                return BadRequest("Valid X-Order-Token header is required.");
            }

            if (order.Id != orderId)
            {
                return BadRequest("Order ID mismatch.");
            }

            try
            {
                var storeDto = await _storeService.GetByIdAsync(order.StoreId, HttpContext.RequestAborted);
                if (storeDto is null)
                {
                    _logger.LogWarning(
                        "Payment preference for order {OrderId}: store {StoreId} not found; preference will omit storefront back_urls",
                        orderId,
                        order.StoreId);
                }

                var (initPoint, preferenceId) = await _paymentService.CreatePaymentPreferenceAsync(orderId, order, storeDto?.Subdomain, HttpContext.RequestAborted);

                _logger.LogInformation(
                    "Payment preference created for order {OrderId}. InitPoint returned: {HasInitPoint}, PreferenceId: {PreferenceId}",
                    orderId, !string.IsNullOrWhiteSpace(initPoint), preferenceId);

                var credentials = await _mercadoPagoResolver.ResolveAsync(order.StoreId, HttpContext.RequestAborted);
                var storePublicKey = credentials?.PublicKey ?? string.Empty;

                return Ok(new PaymentPreferenceResponse
                {
                    InitPoint = initPoint,
                    PreferenceId = preferenceId,
                    PublicKey = storePublicKey
                });
            }
            catch (Exception ex) when (ex is DomainValidationException or InvalidOperationException)
            {
                _logger.LogWarning(ex, "Failed to create payment preference for order {OrderId}: {Message}", orderId, ex.Message);

                return BadRequest(AnonymousPaymentPreferenceError);
            }
        }
    }

    [HttpGet("orders")]
    [Authorize(Roles = "Manager,Cashier")]
    public async Task<ActionResult<PaginatedResponse<EcommerceOrderDto>>> GetOrders(
        [FromQuery] string? status = null,
        [FromQuery] string? fulfillmentMethod = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool needsAttention = false)
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();

        if (needsAttention)
        {
            return Ok(await _orderService.GetNeedsAttentionOrdersAsync(page, pageSize, storeId, HttpContext.RequestAborted));
        }

        var result = await _orderService.GetOrdersAsync(status, page, pageSize, storeId, ParseFulfillmentMethod(fulfillmentMethod), HttpContext.RequestAborted);
        return Ok(result);
    }

    [HttpGet("orders/attention-count")]
    [Authorize(Roles = "Manager,Cashier")]
    public async Task<ActionResult<OrderAttentionCountDto>> GetAttentionCount()
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();

        var count = await _orderService.CountNeedsAttentionAsync(storeId, HttpContext.RequestAborted);
        return Ok(new OrderAttentionCountDto { Count = count });
    }

    [HttpGet("orders/{id:guid}/attention-history")]
    [Authorize(Roles = "Manager,Cashier")]
    public async Task<ActionResult<List<OrderAttentionHistoryDto>>> GetAttentionHistory(Guid id)
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();

        var history = await _orderService.GetAttentionHistoryAsync(id, storeId.Value, User.IsInRole("Manager"), HttpContext.RequestAborted);
        return history is null ? NotFound() : Ok(history);
    }

    [HttpPost("orders/{id:guid}/attention/resolve")]
    [Authorize(Roles = "Manager")]
    public async Task<ActionResult<EcommerceOrderDto>> ResolveAttention(Guid id, [FromBody] ResolveAttentionRequest request)
    {
        if (request is null
            || !Enum.TryParse<OrderAttentionReason>(request.ExpectedReason, ignoreCase: false, out var expectedReason)
            || !Enum.IsDefined(expectedReason)
            || expectedReason == OrderAttentionReason.None
            || request.ExpectedRaisedAt is null)
        {
            return BadRequest("Indicá la alerta que querés resolver.");
        }

        var storeId = User.GetStoreId();
        var userId = User.GetUserId();
        if (storeId is null || userId is null)
            return Forbid();

        try
        {
            return Ok(await _orderService.ResolveAttentionAsync(
                id,
                storeId.Value,
                userId.Value,
                expectedReason,
                request.ExpectedRaisedAt.Value,
                request.StockRestores,
                HttpContext.RequestAborted));
        }
        catch (OrderNotFoundException)
        {
            return NotFound();
        }
        catch (DomainValidationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (OrderConcurrencyException ex)
        {
            _logger.LogWarning(ex, "Attention flag of order {OrderId} could not be resolved", id);
            return Conflict(ex.Message);
        }
    }

    private static FulfillmentMethod? ParseFulfillmentMethod(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return Enum.TryParse<FulfillmentMethod>(value, true, out var result) ? result : null;
    }

    [HttpPut("orders/{id:guid}/status")]
    [Authorize(Roles = "Manager,Cashier")]
    public async Task<ActionResult<EcommerceOrderDto>> UpdateOrderStatus(Guid id, [FromBody] UpdateOrderStatusRequest request)
    {
        var storeId = User.GetStoreId();
        if (storeId is null)
            return Forbid();

        try
        {
            var order = await _orderService.UpdateOrderStatusAsync(id, request.Status, User.GetUserId()?.ToString(), storeId, HttpContext.RequestAborted);
            return Ok(order);
        }
        catch (OrderNotFoundException ex)
        {
            _logger.LogWarning(ex, "Order {OrderId} not found when updating status", id);
            return NotFound();
        }
        catch (ReceiptNumberConflictException ex)
        {
            _logger.LogWarning(ex, "Receipt number conflict converting order {OrderId} to sale", id);
            return Conflict(ex.Message);
        }
        catch (OrderConcurrencyException ex)
        {
            _logger.LogWarning(ex, "Concurrent update of order {OrderId}", id);
            return Conflict(ex.Message);
        }
        catch (InvalidStatusException ex)
        {
            _logger.LogWarning(ex, "Invalid status transition for order {OrderId}", id);
            return BadRequest(ex.Message);
        }
        catch (DomainValidationException ex)
        {
            _logger.LogWarning(ex, "Error updating status for order {OrderId}", id);
            return BadRequest(ex.Message);
        }
    }
}
