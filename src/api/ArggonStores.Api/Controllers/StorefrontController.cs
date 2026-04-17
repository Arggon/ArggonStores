using ArggonStores.Application.DTOs;
using ArggonStores.Application.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/storefront")]
public class StorefrontController : ControllerBase
{
    private readonly StorefrontProductService _productService;
    private readonly CartService _cartService;
    private readonly OrderService _orderService;

    public StorefrontController(StorefrontProductService productService, CartService cartService, OrderService orderService)
    {
        _productService = productService;
        _cartService = cartService;
        _orderService = orderService;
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
