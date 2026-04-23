using ArggonStores.Application.DTOs;
using ArggonStores.Application.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/storefront")]
public class StorefrontController : ControllerBase
{
    private readonly StorefrontProductService _productService;
    private readonly CartService _cartService;
    private readonly OrderService _orderService;
    private readonly PaymentService _paymentService;
    private readonly ILogger<StorefrontController> _logger;

    public StorefrontController(
        StorefrontProductService productService,
        CartService cartService,
        OrderService orderService,
        PaymentService paymentService,
        ILogger<StorefrontController> logger)
    {
        _productService = productService;
        _cartService = cartService;
        _orderService = orderService;
        _paymentService = paymentService;
        _logger = logger;
    }

    [HttpGet("products")]
    [AllowAnonymous]
    public async Task<ActionResult<PaginatedResponse<StorefrontProductDto>>> GetProducts(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 24,
        [FromQuery] Guid? categoryId = null)
    {
        var result = await _productService.GetProductsAsync(search, page, pageSize, categoryId);
        return Ok(result);
    }

    [HttpGet("products/{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<StorefrontProductDto>> GetProductById(Guid id)
    {
        var product = await _productService.GetProductByIdAsync(id);
        return product is null ? NotFound() : Ok(product);
    }

    [HttpGet("carts/{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<EcommerceCartDto>> GetCartById(Guid id)
    {
        var cart = await _cartService.GetCartByIdAsync(id);
        return cart is null ? NotFound() : Ok(cart);
    }

    [HttpPost("carts")]
    [AllowAnonymous]
    public async Task<ActionResult<EcommerceCartDto>> UpsertCart([FromBody] CreateOrUpdateCartRequest request)
    {
        try
        {
            var result = await _cartService.UpsertCartAsync(request);

            if (!result.Found || result.Cart is null)
            {
                return NotFound();
            }

            return result.Created
                ? CreatedAtAction(nameof(GetCartById), new { id = result.Cart.Id }, result.Cart)
                : Ok(result.Cart);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("orders")]
    [AllowAnonymous]
    public async Task<ActionResult<EcommerceOrderDto>> CreateOrder([FromBody] CreateOrderRequest request)
    {
        try
        {
            var order = await _orderService.CreateOrderAsync(request);
            return CreatedAtAction(nameof(GetOrderById), new { id = order.Id }, order);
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
        var order = await _orderService.GetOrderByIdAsync(id);
        return order is null ? NotFound() : Ok(order);
    }

    [HttpGet("orders/status")]
    [AllowAnonymous]
    public async Task<ActionResult<EcommerceOrderDto>> GetOrderStatus([FromQuery] string token)
    {
        var order = await _orderService.GetOrderByTokenAsync(token);
        return order is null ? NotFound() : Ok(order);
    }

    [HttpPost("orders/{orderId:guid}/payment-preference")]
    [AllowAnonymous]
    public async Task<ActionResult<object>> CreatePaymentPreference(Guid orderId, [FromQuery] string? token = null, [FromQuery] string? email = null)
    {
        var order = !string.IsNullOrWhiteSpace(token)
            ? await _orderService.GetOrderEntityByTokenAsync(token)
            : null;

        if (order is null)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                return BadRequest("Order token or email is required.");
            }

            order = await _orderService.GetOrderEntityByIdAsync(orderId);
        }

        if (order is null)
        {
            return NotFound();
        }

        if (!string.IsNullOrWhiteSpace(email)
            && !string.Equals(order.CustomerEmail, email, StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest("Order access verification failed.");
        }

        try
        {
            var (initPoint, preferenceId) = await _paymentService.CreatePaymentPreferenceAsync(orderId, order);

            _logger.LogInformation(
                "Payment preference created for order {OrderId}. InitPoint returned: {HasInitPoint}, PreferenceId: {PreferenceId}",
                orderId, !string.IsNullOrWhiteSpace(initPoint), preferenceId);

            return Ok(new { init_point = initPoint, preference_id = preferenceId });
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
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var result = await _orderService.GetOrdersAsync(status, page, pageSize);
        return Ok(result);
    }

    [HttpPut("orders/{id:guid}/status")]
    [Authorize(Roles = "Manager,Cashier")]
    public async Task<ActionResult<EcommerceOrderDto>> UpdateOrderStatus(Guid id, [FromBody] UpdateOrderStatusRequest request)
    {
        try
        {
            var order = await _orderService.UpdateOrderStatusAsync(id, request.Status, User.FindFirstValue("UserId"));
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
