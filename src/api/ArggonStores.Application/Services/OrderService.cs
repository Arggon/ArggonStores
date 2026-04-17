using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Services;

public class OrderService
{
    private readonly PosDbContext _context;
    private readonly SaleService _saleService;

    public OrderService(PosDbContext context, SaleService saleService)
    {
        _context = context;
        _saleService = saleService;
    }

    public async Task<EcommerceOrderDto> CreateOrderAsync(CreateOrderRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.CustomerName))
        {
            throw new InvalidOperationException("Customer name is required.");
        }

        if (string.IsNullOrWhiteSpace(request.CustomerEmail))
        {
            throw new InvalidOperationException("Customer email is required.");
        }

        var cart = await _context.EcommerceCarts
            .Include(c => c.Items)
            .SingleOrDefaultAsync(c => c.Id == request.CartId);

        if (cart is null)
        {
            throw new InvalidOperationException("Cart not found.");
        }

        if (cart.Items.Count == 0)
        {
            throw new InvalidOperationException("Cart is empty.");
        }

        var productIds = cart.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await _context.Products
            .Where(p => p.IsActive && productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);

        foreach (var item in cart.Items)
        {
            if (!products.TryGetValue(item.ProductId, out var product) || product.Stock < item.Quantity)
            {
                throw new InvalidOperationException($"Product {item.ProductName} is no longer available in the requested quantity.");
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

        return MapOrder(order);
    }

    public async Task<EcommerceOrderDto?> GetOrderByIdAsync(Guid id)
    {
        var order = await _context.EcommerceOrders
            .AsNoTracking()
            .Include(o => o.Items)
            .SingleOrDefaultAsync(o => o.Id == id);

        return order is null ? null : MapOrder(order);
    }

    public async Task<PaginatedResponse<EcommerceOrderDto>> GetOrdersAsync(
        string? status,
        int page,
        int pageSize)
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

        return new PaginatedResponse<EcommerceOrderDto>
        {
            Items = items.Select(MapOrder).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<EcommerceOrderDto> UpdateOrderStatusAsync(Guid id, string newStatusValue, string? processedByUserId)
    {
        var order = await _context.EcommerceOrders
            .Include(o => o.Items)
            .Include(o => o.PaymentTransactions)
            .SingleOrDefaultAsync(o => o.Id == id);

        if (order is null)
        {
            throw new InvalidOperationException("Order not found.");
        }

        if (!Enum.TryParse<EcommerceOrderStatus>(newStatusValue, true, out var newStatus))
        {
            throw new InvalidOperationException("Invalid status value.");
        }

        var oldStatus = order.Status;
        order.Status = newStatus;
        order.UpdatedAt = DateTime.UtcNow;
        order.ProcessedBy = processedByUserId;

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

            await _saleService.CreateSaleFromOrderAsync(order, processedByUserId);
        }
        else if (newStatus == EcommerceOrderStatus.Cancelled && oldStatus == EcommerceOrderStatus.Paid)
        {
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

        return MapOrder(order);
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
