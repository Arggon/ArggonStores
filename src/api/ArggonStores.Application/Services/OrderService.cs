using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ArggonStores.Application.Services;

public class OrderService
{
    private readonly PosDbContext _context;
    private readonly SaleService _saleService;

    private sealed record ProductAvailability(Guid ProductId, decimal AvailableStock);

    public OrderService(PosDbContext context, SaleService saleService)
    {
        _context = context;
        _saleService = saleService;
    }

    public async Task<EcommerceOrderDto> CreateOrderAsync(CreateOrderRequest request, Guid storeId)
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
            .SingleOrDefaultAsync(c => c.Id == request.CartId && c.StoreId == storeId);

        if (cart is null)
        {
            throw new InvalidOperationException("Cart not found.");
        }

        if (cart.Items.Count == 0)
        {
            throw new InvalidOperationException("Cart is empty.");
        }

        var productIds = cart.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await GetProductAvailabilityAsync(productIds, cart.StoreId);

        foreach (var item in cart.Items)
        {
            if (!products.TryGetValue(item.ProductId, out var product) || product.AvailableStock < item.Quantity)
            {
                throw new InvalidOperationException($"Product {item.ProductName} is no longer available in the requested quantity.");
            }
        }

        var now = DateTime.UtcNow;
        var order = new EcommerceOrder
        {
            Id = Guid.NewGuid(),
            StoreId = cart.StoreId,
            SourceCartId = cart.Id,
            OrderToken = GenerateOrderToken(),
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

        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            await _context.EcommerceOrders.AddAsync(order);
            await _context.SaveChangesAsync();

            _context.EcommerceCarts.Remove(cart);
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        return MapOrder(order);
    }

    private async Task<Dictionary<Guid, ProductAvailability>> GetProductAvailabilityAsync(
        IReadOnlyCollection<Guid> productIds,
        Guid? storeId)
    {
        var query = _context.StoreInventories
            .AsNoTracking()
            .Where(si => productIds.Contains(si.ProductId));

        if (storeId.HasValue)
        {
            query = query.Where(si => si.StoreId == storeId.Value);
        }

        return await query
            .GroupBy(si => si.ProductId)
            .Select(g => new ProductAvailability(g.Key, g.Sum(si => si.Stock)))
            .ToDictionaryAsync(p => p.ProductId);
    }

    public async Task<EcommerceOrderDto?> GetOrderByIdAsync(Guid id, Guid? storeId = null)
    {
        var order = await _context.EcommerceOrders
            .AsNoTracking()
            .Include(o => o.Items)
            .SingleOrDefaultAsync(o => o.Id == id);

        if (order is null || (storeId.HasValue && order.StoreId != storeId.Value))
        {
            return null;
        }

        return MapOrder(order);
    }

    public async Task<EcommerceOrder?> GetOrderEntityByIdAsync(Guid id)
    {
        return await _context.EcommerceOrders
            .Include(o => o.Items)
            .Include(o => o.PaymentTransactions)
            .SingleOrDefaultAsync(o => o.Id == id);
    }

    public async Task<EcommerceOrderDto?> GetOrderByTokenAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var order = await _context.EcommerceOrders
            .AsNoTracking()
            .Include(o => o.Items)
            .SingleOrDefaultAsync(o => o.OrderToken == token);

        return order is null ? null : MapOrder(order);
    }

    public async Task<EcommerceOrder?> GetOrderEntityByTokenAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        return await _context.EcommerceOrders
            .Include(o => o.Items)
            .Include(o => o.PaymentTransactions)
            .SingleOrDefaultAsync(o => o.OrderToken == token);
    }

    public async Task<PaginatedResponse<EcommerceOrderDto>> GetOrdersAsync(
        string? status,
        int page,
        int pageSize,
        Guid? storeId = null,
        FulfillmentMethod? fulfillmentMethod = null)
    {
        var query = _context.EcommerceOrders
            .AsNoTracking()
            .Include(o => o.Items)
            .Where(o => storeId == null || o.StoreId == storeId)
            .AsQueryable();

        if (fulfillmentMethod.HasValue)
        {
            query = query.Where(o => o.FulfillmentMethod == fulfillmentMethod.Value);
        }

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

    public async Task<EcommerceOrderDto> UpdateOrderStatusAsync(Guid id, string newStatusValue, string? processedByUserId, Guid? storeId = null)
    {
        var supportsTransaction = _context.Database.ProviderName != "Microsoft.EntityFrameworkCore.InMemory";
        IDbContextTransaction? transaction = null;
        var now = DateTime.UtcNow;
        Guid? parsedProcessedByUserId = processedByUserId != null && Guid.TryParse(processedByUserId, out var parsedUserId)
            ? parsedUserId
            : null;

        try
        {
            if (supportsTransaction)
            {
                transaction = await _context.Database.BeginTransactionAsync();
            }

            var order = await _context.EcommerceOrders
                .Include(o => o.Items)
                .Include(o => o.PaymentTransactions)
                .SingleOrDefaultAsync(o => o.Id == id);

            if (order is null || (storeId.HasValue && order.StoreId != storeId.Value))
            {
                throw new InvalidOperationException("Order not found.");
            }

            if (!Enum.TryParse<EcommerceOrderStatus>(newStatusValue, true, out var newStatus))
            {
                throw new InvalidOperationException("Invalid status value.");
            }

            var oldStatus = order.Status;
            if (!IsValidOrderStatusTransition(oldStatus, newStatus))
            {
                throw new InvalidOperationException($"Invalid status transition from {oldStatus} to {newStatus}");
            }

            var orderStoreId = order.StoreId;

            if (newStatus == EcommerceOrderStatus.Paid && oldStatus != EcommerceOrderStatus.Paid)
            {
                if (!orderStoreId.HasValue)
                {
                    throw new InvalidOperationException("Order must be associated with a store to be paid.");
                }

                // Validate stock sufficiency before any state mutation
                foreach (var item in order.Items)
                {
                    var inventory = await _context.StoreInventories.FirstOrDefaultAsync(si => si.StoreId == orderStoreId.Value && si.ProductId == item.ProductId);
                    if (inventory is null || inventory.Stock < item.Quantity)
                    {
                        throw new InvalidOperationException($"Insufficient stock for product {item.ProductName}.");
                    }
                }

                order.Status = newStatus;
                order.UpdatedAt = now;
                order.ProcessedBy = processedByUserId;
                order.PaymentStatus = PaymentStatus.Paid;
                order.PaidAt = now;

                foreach (var item in order.Items)
                {
                    var inventory = orderStoreId.HasValue ? await _context.StoreInventories.FirstOrDefaultAsync(si => si.StoreId == orderStoreId.Value && si.ProductId == item.ProductId) : null;
                    if (inventory != null && orderStoreId.HasValue)
                    {
                        inventory.Stock -= item.Quantity;
                        if (inventory.Stock < 0) inventory.Stock = 0;
                    }
                }

                await _saleService.CreateSaleFromOrderAsync(order, processedByUserId);
            }
            else if (newStatus == EcommerceOrderStatus.Cancelled
                && (oldStatus == EcommerceOrderStatus.Paid || oldStatus == EcommerceOrderStatus.Fulfilled))
            {
                order.Status = newStatus;
                order.UpdatedAt = now;
                order.ProcessedBy = processedByUserId;

                foreach (var item in order.Items)
                {
                    var inventory = orderStoreId.HasValue ? await _context.StoreInventories.FirstOrDefaultAsync(si => si.StoreId == orderStoreId.Value && si.ProductId == item.ProductId) : null;
                    if (inventory != null && orderStoreId.HasValue)
                    {
                        inventory.Stock += item.Quantity;

                        _context.StockMovements.Add(new StockMovement
                        {
                            Id = Guid.NewGuid(),
                            ProductId = item.ProductId,
                            StoreId = orderStoreId.Value,
                            Quantity = item.Quantity,
                            Type = MovementType.Inbound,
                            CreatedAt = now,
                            UserId = parsedProcessedByUserId,
                            Notes = $"Order {order.OrderToken} cancelled"
                        });
                    }
                }

                order.PaymentStatus = PaymentStatus.Refunded;

                var sale = await _context.Sales.FirstOrDefaultAsync(s => s.ExternalId == order.Id);
                if (sale is not null && sale.Status == SaleStatus.Completed)
                {
                    sale.Status = SaleStatus.Voided;
                }
            }
            else
            {
                order.Status = newStatus;
                order.UpdatedAt = now;
                order.ProcessedBy = processedByUserId;
            }

            await _context.SaveChangesAsync();

            if (transaction is not null)
            {
                await transaction.CommitAsync();
            }

            return MapOrder(order);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync();
            }

            throw;
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    public async Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string paymentStatus)
    {
        return await UpdatePaymentStatusAsync(orderId, null, paymentStatus);
    }

    public async Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string? providerReference, string paymentStatus)
    {
        var supportsTransaction = _context.Database.ProviderName != "Microsoft.EntityFrameworkCore.InMemory";
        IDbContextTransaction? transactionScope = null;
        var now = DateTime.UtcNow;

        try
        {
            if (supportsTransaction)
            {
                transactionScope = await _context.Database.BeginTransactionAsync();
            }

            var order = await _context.EcommerceOrders
                .Include(o => o.Items)
                .Include(o => o.PaymentTransactions)
                .SingleOrDefaultAsync(o => o.Id == orderId);

            if (order is null)
            {
                throw new InvalidOperationException("Order not found.");
            }

            var mappedPaymentStatus = MapPaymentStatus(paymentStatus);
            var mappedOrderStatus = MapOrderStatus(mappedPaymentStatus);

            if (order.Status is EcommerceOrderStatus.Cancelled or EcommerceOrderStatus.Fulfilled)
            {
                throw new InvalidOperationException("Cannot update payment status for an order that is already cancelled or fulfilled");
            }

            var orderStoreId = order.StoreId;

            if (order.Status == EcommerceOrderStatus.Paid && mappedOrderStatus != EcommerceOrderStatus.Paid)
            {
                throw new InvalidOperationException("Paid orders cannot be moved to a non-paid payment status.");
            }

            var paymentTransaction = order.PaymentTransactions.SingleOrDefault();
            if (paymentTransaction is null)
            {
                throw new InvalidOperationException("Payment transaction not found.");
            }

            var wasPaid = order.Status == EcommerceOrderStatus.Paid;

            if (mappedPaymentStatus == PaymentStatus.Paid && !wasPaid)
            {
                if (!orderStoreId.HasValue)
                {
                    throw new InvalidOperationException("Order must be associated with a store to be paid.");
                }

                // Validate stock sufficiency before any state mutation
                foreach (var item in order.Items)
                {
                    var inventory = await _context.StoreInventories
                        .FirstOrDefaultAsync(si => si.StoreId == orderStoreId.Value && si.ProductId == item.ProductId);
                    if (inventory is null || inventory.Stock < item.Quantity)
                    {
                        throw new InvalidOperationException($"Insufficient stock for product {item.ProductName}.");
                    }
                }
            }

            paymentTransaction.Status = mappedPaymentStatus;
            paymentTransaction.ProviderReference = string.IsNullOrWhiteSpace(providerReference)
                ? paymentTransaction.ProviderReference
                : providerReference.Trim();
            paymentTransaction.CompletedAt = mappedPaymentStatus == PaymentStatus.Pending ? null : now;

            order.PaymentStatus = mappedPaymentStatus;
            order.Status = mappedOrderStatus;
            order.UpdatedAt = now;

            if (mappedPaymentStatus == PaymentStatus.Paid && !wasPaid)
            {
                order.PaidAt = now;

                foreach (var item in order.Items)
                {
                    var inventory = orderStoreId.HasValue ? await _context.StoreInventories
                        .FirstOrDefaultAsync(si => si.StoreId == orderStoreId.Value && si.ProductId == item.ProductId) : null;
                    if (inventory != null && orderStoreId.HasValue)
                    {
                        inventory.Stock -= item.Quantity;
                        if (inventory.Stock < 0) inventory.Stock = 0;
                        inventory.UpdatedAt = now;
                    }
                }

                await _saleService.CreateSaleFromOrderAsync(order, null);
            }

            await _context.SaveChangesAsync();

            if (transactionScope is not null)
            {
                await transactionScope.CommitAsync();
            }

            return MapOrder(order);
        }
        catch
        {
            if (transactionScope is not null)
            {
                await transactionScope.RollbackAsync();
            }

            throw;
        }
        finally
        {
            if (transactionScope is not null)
            {
                await transactionScope.DisposeAsync();
            }
        }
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
            OrderToken = order.OrderToken,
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

    private static PaymentStatus MapPaymentStatus(string paymentStatus)
    {
        if (Enum.TryParse<PaymentStatus>(paymentStatus, true, out var parsedStatus))
        {
            return parsedStatus;
        }

        return paymentStatus.Trim().ToLowerInvariant() switch
        {
            "approved" => PaymentStatus.Paid,
            "rejected" => PaymentStatus.Failed,
            "pending" => PaymentStatus.Pending,
            _ => throw new InvalidOperationException("Invalid payment status value.")
        };
    }

    private static EcommerceOrderStatus MapOrderStatus(PaymentStatus paymentStatus)
    {
        return paymentStatus switch
        {
            PaymentStatus.Paid => EcommerceOrderStatus.Paid,
            PaymentStatus.Failed => EcommerceOrderStatus.Failed,
            PaymentStatus.Pending => EcommerceOrderStatus.PendingPayment,
            _ => throw new InvalidOperationException("Unsupported payment status value.")
        };
    }

    private static bool IsValidOrderStatusTransition(EcommerceOrderStatus currentStatus, EcommerceOrderStatus newStatus)
    {
        if (currentStatus == newStatus)
        {
            return true;
        }

        return currentStatus switch
        {
            EcommerceOrderStatus.PendingPayment => newStatus is EcommerceOrderStatus.Paid or EcommerceOrderStatus.Cancelled,
            EcommerceOrderStatus.Paid => newStatus is EcommerceOrderStatus.Fulfilled or EcommerceOrderStatus.Cancelled,
            EcommerceOrderStatus.Fulfilled => newStatus == EcommerceOrderStatus.Cancelled,
            EcommerceOrderStatus.Cancelled => false,
            _ => false
        };
    }

    private static string GenerateOrderToken()
    {
        return Guid.NewGuid().ToString("N");
    }
}
