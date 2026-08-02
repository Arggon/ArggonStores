using ArggonStores.Application.Cart;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Sales;
using ArggonStores.Shared.Store;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Payments;
using ArggonStores.Application.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Enums;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/storefront")]
public class StorefrontController : ControllerBase
{
    private readonly IStorefrontProductService _productService;
    private readonly ICartService _cartService;
    private readonly IOrderService _orderService;
    private readonly IPaymentService _paymentService;
    private readonly IStoreService _storeService;
    private readonly IUserRepository _userRepository;
    private readonly IOptions<PosSettings> _posSettings;
    private readonly ILogger<StorefrontController> _logger;

    public StorefrontController(
        IStorefrontProductService productService,
        ICartService cartService,
        IOrderService orderService,
        IPaymentService paymentService,
        IStoreService storeService,
        IUserRepository userRepository,
        IOptions<PosSettings> posSettings,
        ILogger<StorefrontController> logger)
    {
        _productService = productService;
        _cartService = cartService;
        _orderService = orderService;
        _paymentService = paymentService;
        _storeService = storeService;
        _userRepository = userRepository;
        _posSettings = posSettings;
        _logger = logger;
    }

    [HttpGet("products")]
    [AllowAnonymous]
    public async Task<ActionResult<PaginatedResponse<StorefrontProductDto>>> GetProducts(
        [FromQuery] string? subdomain = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 24,
        [FromQuery] Guid? categoryId = null)
    {
        if (string.IsNullOrWhiteSpace(subdomain))
        {
            return Ok(new PaginatedResponse<StorefrontProductDto>
            {
                Items = [],
                Page = page,
                PageSize = pageSize,
                TotalCount = 0
            });
        }

        var normalizedSubdomain = subdomain.Trim().ToLower();
        var store = await _storeService.GetBySubdomainAsync(normalizedSubdomain);

        if (store is null || !store.IsActive)
        {
            return Ok(new PaginatedResponse<StorefrontProductDto>
            {
                Items = [],
                Page = page,
                PageSize = pageSize,
                TotalCount = 0
            });
        }

        var result = await _productService.GetProductsAsync(search, page, pageSize, categoryId, store.Id);

        return Ok(result);
    }

    [HttpGet("products/{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<StorefrontProductDto>> GetProductById(Guid id, [FromQuery] string? subdomain = null)
    {
        Guid? storeId = null;
        if (!string.IsNullOrWhiteSpace(subdomain))
        {
            var normalized = subdomain.Trim().ToLower();
            var store = await _storeService.GetBySubdomainAsync(normalized);

            if (store is null)
                return NotFound();

            storeId = store.Id;
        }

        var product = await _productService.GetProductByIdAsync(id, storeId);
        return product is null ? NotFound() : Ok(product);
    }

    [HttpGet("carts/{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<PublicCartDto>> GetCartById(Guid id, [FromQuery] string subdomain)
    {
        var (storeId, normalizedSubdomain, error) = await ResolveRequiredStoreAsync(subdomain);
        if (error is not null)
        {
            return error;
        }

        var cart = await _cartService.GetCartByIdAsync(id, storeId!.Value);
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
    public async Task<ActionResult<PublicCartDto>> UpsertCart(
            [FromBody] CreateOrUpdateCartRequest request,
            [FromQuery] string subdomain)
    {
        try
        {
            var (storeId, normalizedSubdomain, error) = await ResolveRequiredStoreAsync(subdomain);
            if (error is not null)
            {
                return error;
            }

            var result = await _cartService.UpsertCartAsync(request, storeId!.Value);

            if (!result.Found || result.Cart is null)
            {
                return NotFound();
            }

            var publicCart = new PublicCartDto
            {
                Id = result.Cart.Id,
                SubTotal = result.Cart.SubTotal,
                TaxTotal = result.Cart.TaxTotal,
                Total = result.Cart.Total,
                CreatedAt = result.Cart.CreatedAt,
                UpdatedAt = result.Cart.UpdatedAt,
                Items = result.Cart.Items
            };

            return result.Created
                ? CreatedAtAction(nameof(GetCartById), new { id = publicCart.Id, subdomain = normalizedSubdomain }, publicCart)
                : Ok(publicCart);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpDelete("carts/{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult> DeleteCart(Guid id, [FromQuery] string subdomain)
    {
        try
        {
            var (storeId, _, error) = await ResolveRequiredStoreAsync(subdomain);
            if (error is not null)
            {
                return error;
            }

            var deleted = await _cartService.DeleteCartAsync(id, storeId!.Value);
            return deleted ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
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

    private async Task<(Guid? StoreId, string? NormalizedSubdomain, ActionResult? Error)> ResolveRequiredStoreAsync(string? subdomain)
    {
        if (string.IsNullOrWhiteSpace(subdomain))
        {
            return (null, null, BadRequest("Subdomain is required."));
        }

        var normalizedSubdomain = subdomain.Trim().ToLower();
        var store = await _storeService.GetBySubdomainAsync(normalizedSubdomain);

        if (store is null || !store.IsActive)
        {
            return (null, null, NotFound("Store not found."));
        }

        return (store.Id, normalizedSubdomain, null);
    }

    [HttpPost("orders")]
    [AllowAnonymous]
    public async Task<ActionResult<AnonymousOrderResponseDto>> CreateOrder([FromBody] CreateOrderRequest request, [FromQuery] string subdomain)
    {
        try
        {
            var (storeId, _, error) = await ResolveRequiredStoreAsync(subdomain);
            if (error is not null)
            {
                return error;
            }

            var order = await _orderService.CreateOrderAsync(request, storeId!.Value);

            var response = new AnonymousOrderResponseDto
            {
                Id = order.Id,
                OrderToken = order.OrderToken,
                Status = order.Status,
                PaymentStatus = order.PaymentStatus,
                Total = order.Total,
                CreatedAt = order.CreatedAt
            };

            return CreatedAtAction(nameof(GetOrderById), new { id = response.Id }, response);
        }
        catch (InvalidOperationException ex) when (ex.Message == "Cart not found.")
        {
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("orders/{id:guid}")]
    [Authorize(Roles = "Manager,Cashier")]
    public async Task<ActionResult<EcommerceOrderDto>> GetOrderById(Guid id)
    {
        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();
        var order = await _orderService.GetOrderByIdAsync(id, storeId);
        return order is null ? NotFound() : Ok(order);
    }

    [HttpGet("orders/status")]
    [AllowAnonymous]
    public async Task<ActionResult<PublicOrderDto>> GetOrderStatus()
    {
        var token = Request.Headers["X-Order-Token"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(token))
        {
            return BadRequest("X-Order-Token header is required.");
        }

        var order = await _orderService.GetOrderByTokenAsync(token);
        if (order is null)
        {
            return NotFound();
        }

        var publicOrder = new PublicOrderDto
        {
            Id = order.Id,
            Status = order.Status,
            PaymentStatus = order.PaymentStatus,
            Total = order.Total,
            CreatedAt = order.CreatedAt,
            PaidAt = order.PaidAt,
            Items = order.Items
        };

        return Ok(publicOrder);
    }

    [HttpPost("orders/{orderId:guid}/payment-preference")]
    [AllowAnonymous]
    public async Task<ActionResult<object>> CreatePaymentPreference(Guid orderId)
    {
        var token = Request.Headers["X-Order-Token"].FirstOrDefault();

        var order = !string.IsNullOrWhiteSpace(token)
            ? await _orderService.GetOrderEntityByTokenAsync(token)
            : null;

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
            var storeDto = order.StoreId.HasValue
                ? await _storeService.GetByIdAsync(order.StoreId.Value)
                : null;

            var storefrontBaseUrl = storeDto is not null
                ? $"{Request.Scheme}://{Request.Host}/marketplace/stores/{storeDto.Subdomain}"
                : null;

            var (initPoint, preferenceId) = await _paymentService.CreatePaymentPreferenceAsync(orderId, order, storefrontBaseUrl);

            _logger.LogInformation(
                "Payment preference created for order {OrderId}. InitPoint returned: {HasInitPoint}, PreferenceId: {PreferenceId}",
                orderId, !string.IsNullOrWhiteSpace(initPoint), preferenceId);

            return Ok(new { init_point = initPoint, preference_id = preferenceId, public_key = _posSettings.Value.MercadoPago.PublicKey });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Failed to create payment preference for order {OrderId}: {Message}", orderId, ex.Message);

            if (ex.Message == "Cannot create payment preference for a paid order.")
            {
                return BadRequest(ex.Message);
            }

            return BadRequest(ex.Message);
        }
    }

    [HttpGet("orders")]
    [Authorize(Roles = "Manager,Cashier")]
    public async Task<ActionResult<PaginatedResponse<EcommerceOrderDto>>> GetOrders(
        [FromQuery] string? status = null,
        [FromQuery] string? fulfillmentMethod = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();

        var result = await _orderService.GetOrdersAsync(status, page, pageSize, storeId, ParseFulfillmentMethod(fulfillmentMethod));
        return Ok(result);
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
        var storeId = await GetCurrentUserStoreIdAsync();
        if (storeId is null)
            return Forbid();

        try
        {
            var order = await _orderService.UpdateOrderStatusAsync(id, request.Status, User.FindFirstValue("UserId"), storeId);
            return Ok(order);
        }
        catch (InvalidOperationException ex) when (ex.Message == "Order not found.")
        {
            return NotFound();
        }
        catch (InvalidOperationException ex) when (ex.Message == "Invalid status value.")
        {
            return BadRequest(ex.Message);
        }
    }
}
