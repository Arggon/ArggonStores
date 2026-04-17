using ArggonStores.Application.DTOs;
using ArggonStores.Application.Services;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Api.Controllers;

[ApiController]
[Route("api/storefront")]
public class StorefrontController : ControllerBase
{
    private readonly PosDbContext _context;
    private readonly SaleService _saleService;

    public StorefrontController(PosDbContext context, SaleService saleService)
    {
        _context = context;
        _saleService = saleService;
    }

    [HttpGet("products")]
    [AllowAnonymous]
    public async Task<ActionResult<PaginatedResponse<StorefrontProductDto>>> GetProducts(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 24,
        [FromQuery] Guid? categoryId = null)
    {
        var query = _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.IsActive && p.Stock > 0);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var lower = search.ToLower();
            query = query.Where(p => p.Name.ToLower().Contains(lower) || p.Barcode.ToLower().Contains(lower));
        }

        if (categoryId.HasValue)
        {
            query = query.Where(p => p.CategoryId == categoryId.Value);
        }

        var totalCount = await query.CountAsync();
        var products = await query
            .OrderBy(p => p.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return Ok(new PaginatedResponse<StorefrontProductDto>
        {
            Items = products.Select(MapStorefrontProduct).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        });
    }

    [HttpGet("products/{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<StorefrontProductDto>> GetProductById(Guid id)
    {
        var product = await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .SingleOrDefaultAsync(p => p.Id == id && p.IsActive);

        return product is null ? NotFound() : Ok(MapStorefrontProduct(product));
    }

    [HttpGet("carts/{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<EcommerceCartDto>> GetCartById(Guid id)
    {
        var cart = await _context.EcommerceCarts
            .AsNoTracking()
            .Include(c => c.Items)
            .SingleOrDefaultAsync(c => c.Id == id);

        return cart is null ? NotFound() : Ok(MapCart(cart));
    }

    [HttpPost("carts")]
    [AllowAnonymous]
    public async Task<ActionResult<EcommerceCartDto>> UpsertCart([FromBody] CreateOrUpdateCartRequest request)
    {
        if (request.Items.Count == 0)
        {
            return BadRequest("At least one item is required.");
        }

        var products = await LoadProductsAsync(request.Items);
        if (products.Count != request.Items.Select(i => i.ProductId).Distinct().Count())
        {
            return BadRequest("One or more products are unavailable.");
        }

        var now = DateTime.UtcNow;
        EcommerceCart? cart;

        if (request.CartId.HasValue)
        {
            cart = await _context.EcommerceCarts
                .Include(c => c.Items)
                .SingleOrDefaultAsync(c => c.Id == request.CartId.Value);

            if (cart is null)
            {
                return NotFound();
            }

            _context.EcommerceCartItems.RemoveRange(cart.Items);
            cart.Items.Clear();
        }
        else
        {
            cart = new EcommerceCart
            {
                Id = Guid.NewGuid(),
                CreatedAt = now
            };

            await _context.EcommerceCarts.AddAsync(cart);
        }

        var cartItems = new List<EcommerceCartItem>();
        decimal subtotal = 0m;
        decimal taxTotal = 0m;

        foreach (var requestItem in request.Items)
        {
            if (requestItem.Quantity <= 0)
            {
                return BadRequest("Quantity must be greater than zero.");
            }

            if (!products.TryGetValue(requestItem.ProductId, out var product))
            {
                return BadRequest("One or more products are unavailable.");
            }

            if (product.Stock < requestItem.Quantity)
            {
                return BadRequest($"Insufficient stock for {product.Name}.");
            }

            var lineSubtotal = RoundMoney(product.Price * requestItem.Quantity);
            var lineTaxTotal = RoundMoney(lineSubtotal * product.TaxRate);
            var lineTotal = RoundMoney(lineSubtotal + lineTaxTotal);

            subtotal += lineSubtotal;
            taxTotal += lineTaxTotal;

            cartItems.Add(new EcommerceCartItem
            {
                Id = Guid.NewGuid(),
                Cart = cart,
                ProductId = product.Id,
                ProductName = product.Name,
                Barcode = product.Barcode,
                UnitPrice = product.Price,
                Quantity = requestItem.Quantity,
                TaxRate = product.TaxRate,
                LineSubTotal = lineSubtotal,
                LineTaxTotal = lineTaxTotal,
                LineTotal = lineTotal
            });
        }

        cart.CustomerEmail = string.IsNullOrWhiteSpace(request.CustomerEmail) ? null : request.CustomerEmail.Trim();
        cart.SubTotal = RoundMoney(subtotal);
        cart.TaxTotal = RoundMoney(taxTotal);
        cart.Total = RoundMoney(subtotal + taxTotal);
        cart.UpdatedAt = now;
        cart.Items = cartItems;

        await _context.SaveChangesAsync();

        var response = MapCart(cart);
        return request.CartId.HasValue
            ? Ok(response)
            : CreatedAtAction(nameof(GetCartById), new { id = cart.Id }, response);
    }

    [HttpPost("orders")]
    [AllowAnonymous]
    public async Task<ActionResult<EcommerceOrderDto>> CreateOrder([FromBody] CreateOrderRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.CustomerName))
        {
            return BadRequest("Customer name is required.");
        }

        if (string.IsNullOrWhiteSpace(request.CustomerEmail))
        {
            return BadRequest("Customer email is required.");
        }

        var cart = await _context.EcommerceCarts
            .Include(c => c.Items)
            .SingleOrDefaultAsync(c => c.Id == request.CartId);

        if (cart is null)
        {
            return NotFound("Cart not found.");
        }

        if (cart.Items.Count == 0)
        {
            return BadRequest("Cart is empty.");
        }

        var products = await LoadProductsAsync(cart.Items.Select(i => new CartLineRequest
        {
            ProductId = i.ProductId,
            Quantity = i.Quantity
        }));

        foreach (var item in cart.Items)
        {
            if (!products.TryGetValue(item.ProductId, out var product) || product.Stock < item.Quantity)
            {
                return BadRequest($"Product {item.ProductName} is no longer available in the requested quantity.");
            }
        }

        var now = DateTime.UtcNow;
        var order = new EcommerceOrder
        {
            Id = Guid.NewGuid(),
            SourceCartId = cart.Id,
            CustomerName = request.CustomerName.Trim(),
            CustomerEmail = request.CustomerEmail.Trim(),
            CustomerPhone = string.IsNullOrWhiteSpace(request.CustomerPhone) ? null : request.CustomerPhone.Trim(),
            FulfillmentMethod = request.FulfillmentMethod,
            ShippingAddressLine1 = request.ShippingAddressLine1,
            ShippingAddressLine2 = request.ShippingAddressLine2,
            City = request.City,
            StateOrProvince = request.StateOrProvince,
            PostalCode = request.PostalCode,
            Notes = request.Notes,
            SubTotal = cart.SubTotal,
            TaxTotal = cart.TaxTotal,
            Total = cart.Total,
            Status = EcommerceOrderStatus.PendingPayment,
            PaymentStatus = PaymentStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now,
            Items = cart.Items.Select(item => new EcommerceOrderItem
            {
                Id = Guid.NewGuid(),
                ProductId = item.ProductId,
                ProductName = item.ProductName,
                Barcode = item.Barcode,
                UnitPrice = item.UnitPrice,
                Quantity = item.Quantity,
                TaxRate = item.TaxRate,
                LineSubTotal = item.LineSubTotal,
                LineTaxTotal = item.LineTaxTotal,
                LineTotal = item.LineTotal
            }).ToList(),
            PaymentTransactions =
            [
                new PaymentTransaction
                {
                    Id = Guid.NewGuid(),
                    Provider = "MercadoPago",
                    Amount = cart.Total,
                    Status = PaymentStatus.Pending,
                    CreatedAt = now
                }
            ]
        };

        await _context.EcommerceOrders.AddAsync(order);
        await _context.SaveChangesAsync();

        return CreatedAtAction(nameof(GetOrderById), new { id = order.Id }, MapOrder(order));
    }

    [HttpGet("orders/{id:guid}")]
    [Authorize(Roles = "Manager,Cashier")]
    public async Task<ActionResult<EcommerceOrderDto>> GetOrderById(Guid id)
    {
        var order = await _context.EcommerceOrders
            .AsNoTracking()
            .Include(o => o.Items)
            .SingleOrDefaultAsync(o => o.Id == id);

        return order is null ? NotFound() : Ok(MapOrder(order));
    }

    [HttpGet("orders")]
    [Authorize(Roles = "Manager,Cashier")]
    public async Task<ActionResult<PaginatedResponse<EcommerceOrderDto>>> GetOrders(
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var query = _context.EcommerceOrders
            .AsNoTracking()
            .Include(o => o.Items)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status)
            && Enum.TryParse<EcommerceOrderStatus>(status, true, out var parsedStatus))
        {
            query = query.Where(o => o.Status == parsedStatus);
        }

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return Ok(new PaginatedResponse<EcommerceOrderDto>
        {
            Items = items.Select(MapOrder).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        });
    }

    [HttpPut("orders/{id:guid}/status")]
    [Authorize(Roles = "Manager,Cashier")]
    public async Task<ActionResult<EcommerceOrderDto>> UpdateOrderStatus(Guid id, [FromBody] UpdateOrderStatusRequest request)
    {
        var order = await _context.EcommerceOrders
            .Include(o => o.Items)
            .Include(o => o.PaymentTransactions)
            .SingleOrDefaultAsync(o => o.Id == id);

        if (order is null)
        {
            return NotFound();
        }

        if (!Enum.TryParse<EcommerceOrderStatus>(request.Status, true, out var newStatus))
        {
            return BadRequest("Invalid status value.");
        }

        var oldStatus = order.Status;
        order.Status = newStatus;
        order.UpdatedAt = DateTime.UtcNow;
        order.ProcessedBy = User.FindFirstValue(ClaimTypes.NameIdentifier);

        // Handle payment status transitions
        if (newStatus == EcommerceOrderStatus.Paid && oldStatus != EcommerceOrderStatus.Paid)
        {
            order.PaymentStatus = PaymentStatus.Paid;
            order.PaidAt = DateTime.UtcNow;

            foreach (var item in order.Items)
            {
                var product = await _context.Products.FindAsync(item.ProductId);
                if (product != null)
                {
                    product.Stock -= item.Quantity;
                    if (product.Stock < 0) product.Stock = 0;
                }
            }

            var processedBy = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var sale = await _saleService.CreateSaleFromOrderAsync(order, processedBy);
        }
        else if (newStatus == EcommerceOrderStatus.Cancelled && oldStatus == EcommerceOrderStatus.Paid)
        {
            // Refund stock when cancelling a paid order
            foreach (var item in order.Items)
            {
                var product = await _context.Products.FindAsync(item.ProductId);
                if (product != null)
                {
                    product.Stock += item.Quantity;
                }
            }
            order.PaymentStatus = PaymentStatus.Refunded;
        }

        await _context.SaveChangesAsync();

        return Ok(MapOrder(order));
    }

    private async Task<Dictionary<Guid, Product>> LoadProductsAsync(IEnumerable<CartLineRequest> items)
    {
        var productIds = items.Select(i => i.ProductId).Distinct().ToList();

        return await _context.Products
            .Where(p => p.IsActive && productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);
    }

    private static StorefrontProductDto MapStorefrontProduct(Product product)
    {
        return new StorefrontProductDto
        {
            Id = product.Id,
            Barcode = product.Barcode,
            Name = product.Name,
            Description = product.Description,
            Price = product.Price,
            TaxRate = product.TaxRate,
            UnitType = product.UnitType.ToString(),
            CategoryName = product.Category?.Name,
            AvailableStock = product.Stock,
            InStock = product.Stock > 0
        };
    }

    private static EcommerceCartDto MapCart(EcommerceCart cart)
    {
        return new EcommerceCartDto
        {
            Id = cart.Id,
            CustomerEmail = cart.CustomerEmail,
            SubTotal = cart.SubTotal,
            TaxTotal = cart.TaxTotal,
            Total = cart.Total,
            CreatedAt = cart.CreatedAt,
            UpdatedAt = cart.UpdatedAt,
            Items = cart.Items
                .OrderBy(i => i.ProductName)
                .Select(i => new EcommerceCartItemDto
                {
                    ProductId = i.ProductId,
                    ProductName = i.ProductName,
                    Barcode = i.Barcode,
                    UnitPrice = i.UnitPrice,
                    Quantity = i.Quantity,
                    TaxRate = i.TaxRate,
                    LineSubTotal = i.LineSubTotal,
                    LineTaxTotal = i.LineTaxTotal,
                    LineTotal = i.LineTotal
                })
                .ToList()
        };
    }

    private static EcommerceOrderDto MapOrder(EcommerceOrder order)
    {
        return new EcommerceOrderDto
        {
            Id = order.Id,
            SourceCartId = order.SourceCartId,
            CustomerName = order.CustomerName,
            CustomerEmail = order.CustomerEmail,
            CustomerPhone = order.CustomerPhone,
            FulfillmentMethod = order.FulfillmentMethod.ToString(),
            ShippingAddressLine1 = order.ShippingAddressLine1,
            ShippingAddressLine2 = order.ShippingAddressLine2,
            City = order.City,
            StateOrProvince = order.StateOrProvince,
            PostalCode = order.PostalCode,
            Notes = order.Notes,
            SubTotal = order.SubTotal,
            TaxTotal = order.TaxTotal,
            Total = order.Total,
            Status = order.Status.ToString(),
            PaymentStatus = order.PaymentStatus.ToString(),
            CreatedAt = order.CreatedAt,
            UpdatedAt = order.UpdatedAt,
            PaidAt = order.PaidAt,
            ProcessedBy = order.ProcessedBy,
            Items = order.Items
                .OrderBy(i => i.ProductName)
                .Select(i => new EcommerceOrderItemDto
                {
                    ProductId = i.ProductId,
                    ProductName = i.ProductName,
                    Barcode = i.Barcode,
                    UnitPrice = i.UnitPrice,
                    Quantity = i.Quantity,
                    TaxRate = i.TaxRate,
                    LineSubTotal = i.LineSubTotal,
                    LineTaxTotal = i.LineTaxTotal,
                    LineTotal = i.LineTotal
                })
                .ToList()
        };
    }

    private static decimal RoundMoney(decimal value)
    {
        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}
