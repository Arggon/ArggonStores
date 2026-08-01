using ArggonStores.Application.Orders;
using ArggonStores.Shared.Products;
using ArggonStores.Application.Sales;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Orders;

public class OrderService : IOrderService
{
    private readonly IOrderRepository _orderRepository;
    private readonly ISaleRepository _saleRepository;
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IStockMovementRepository _stockMovementRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICartRepository _cartRepository;
    private readonly ISaleService _saleService;

    private sealed record ProductAvailability(Guid ProductId, decimal AvailableStock);

    public OrderService(
        IOrderRepository orderRepository,
        ISaleRepository saleRepository,
        IStoreInventoryRepository storeInventoryRepository,
        IStockMovementRepository stockMovementRepository,
        IUnitOfWork unitOfWork,
        ICartRepository cartRepository,
        ISaleService saleService)
    {
        _orderRepository = orderRepository;
        _saleRepository = saleRepository;
        _storeInventoryRepository = storeInventoryRepository;
        _stockMovementRepository = stockMovementRepository;
        _unitOfWork = unitOfWork;
        _cartRepository = cartRepository;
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

        var cart = await _cartRepository.GetWithItemsAsync(request.CartId);

        if (cart is null || cart.StoreId != storeId)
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
            FulfillmentMethod = Enum.Parse<FulfillmentMethod>(request.FulfillmentMethod, ignoreCase: true),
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

        try
        {
            await _orderRepository.AddAsync(order);
            _cartRepository.Remove(cart);
            await _unitOfWork.SaveChangesAsync();
        }
        catch
        {
            throw;
        }

        return MapOrder(order);
    }

    private async Task<Dictionary<Guid, ProductAvailability>> GetProductAvailabilityAsync(
        IReadOnlyCollection<Guid> productIds,
        Guid? storeId)
    {
        var allInventories = await _storeInventoryRepository.GetAllAsync();
        var query = allInventories.Where(si => productIds.Contains(si.ProductId));

        if (storeId.HasValue)
        {
            query = query.Where(si => si.StoreId == storeId.Value);
        }

        return query
            .GroupBy(si => si.ProductId)
            .Select(g => new ProductAvailability(g.Key, g.Sum(si => si.Stock)))
            .ToDictionary(p => p.ProductId);
    }

    public async Task<EcommerceOrderDto?> GetOrderByIdAsync(Guid id, Guid? storeId = null)
    {
        var order = await _orderRepository.GetWithItemsAsync(id);

        if (order is null || (storeId.HasValue && order.StoreId != storeId.Value))
        {
            return null;
        }

        return MapOrder(order);
    }

    public async Task<EcommerceOrder?> GetOrderEntityByIdAsync(Guid id)
    {
        var order = await _orderRepository.GetWithItemsAsync(id);
        if (order is null) return null;
        var orderWithTransactions = await _orderRepository.GetWithTransactionsAsync(id);
        if (orderWithTransactions is not null)
        {
            order.PaymentTransactions = orderWithTransactions.PaymentTransactions;
        }
        return order;
    }

    public async Task<EcommerceOrderDto?> GetOrderByTokenAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var order = await _orderRepository.GetByTokenAsync(token);
        if (order is null) return null;
        var orderWithItems = await _orderRepository.GetWithItemsAsync(order.Id);
        return orderWithItems is null ? null : MapOrder(orderWithItems);
    }

    public async Task<EcommerceOrder?> GetOrderEntityByTokenAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var order = await _orderRepository.GetByTokenAsync(token);
        if (order is null) return null;
        var orderWithItems = await _orderRepository.GetWithItemsAsync(order.Id);
        if (orderWithItems is not null)
        {
            order.Items = orderWithItems.Items;
        }
        var orderWithTransactions = await _orderRepository.GetWithTransactionsAsync(order.Id);
        if (orderWithTransactions is not null)
        {
            order.PaymentTransactions = orderWithTransactions.PaymentTransactions;
        }
        return order;
    }

    public async Task<PaginatedResponse<EcommerceOrderDto>> GetOrdersAsync(
        string? status,
        int page,
        int pageSize,
        Guid? storeId = null,
        FulfillmentMethod? fulfillmentMethod = null)
    {
        var (items, totalCount) = await _orderRepository.GetOrdersPaginatedAsync(
            status, page, pageSize, storeId);

        if (fulfillmentMethod.HasValue)
        {
            items = items.Where(o => o.FulfillmentMethod == fulfillmentMethod.Value).ToList();
        }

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
        var now = DateTime.UtcNow;
        Guid? parsedProcessedByUserId = processedByUserId != null && Guid.TryParse(processedByUserId, out var parsedUserId)
            ? parsedUserId
            : null;

        try
        {
            var order = await _orderRepository.GetWithItemsAsync(id);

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

                foreach (var item in order.Items)
                {
                    var inventory = await _storeInventoryRepository.GetByStoreAndProductAsync(orderStoreId.Value, item.ProductId);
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
                    var inventory = orderStoreId.HasValue ? await _storeInventoryRepository.GetByStoreAndProductAsync(orderStoreId.Value, item.ProductId) : null;
                    if (inventory != null && orderStoreId.HasValue)
                    {
                        inventory.Stock -= item.Quantity;
                        if (inventory.Stock < 0) inventory.Stock = 0;
                        _storeInventoryRepository.Update(inventory);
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
                    var inventory = orderStoreId.HasValue ? await _storeInventoryRepository.GetByStoreAndProductAsync(orderStoreId.Value, item.ProductId) : null;
                    if (inventory != null && orderStoreId.HasValue)
                    {
                        inventory.Stock += item.Quantity;
                        _storeInventoryRepository.Update(inventory);

                        await _stockMovementRepository.AddAsync(new StockMovement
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

                var sale = await _saleRepository.GetByExternalIdAsync(order.Id);
                if (sale is not null && sale.Status == SaleStatus.Completed)
                {
                    sale.Status = SaleStatus.Voided;
                    _saleRepository.Update(sale);
                }
            }
            else
            {
                order.Status = newStatus;
                order.UpdatedAt = now;
                order.ProcessedBy = processedByUserId;
            }

            await _unitOfWork.SaveChangesAsync();

            return MapOrder(order);
        }
        catch
        {
            throw;
        }
    }

    public async Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string paymentStatus)
    {
        return await UpdatePaymentStatusAsync(orderId, null, paymentStatus);
    }

    public async Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string? providerReference, string paymentStatus)
    {
        var now = DateTime.UtcNow;

        try
        {
            var order = await _orderRepository.GetWithTransactionsAsync(orderId);

            if (order is null)
            {
                throw new InvalidOperationException("Order not found.");
            }

            var orderWithItems = await _orderRepository.GetWithItemsAsync(orderId);
            if (orderWithItems is not null)
            {
                order.Items = orderWithItems.Items;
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

                foreach (var item in order.Items)
                {
                    var inventory = await _storeInventoryRepository
                        .GetByStoreAndProductAsync(orderStoreId.Value, item.ProductId);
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
                    var inventory = orderStoreId.HasValue ? await _storeInventoryRepository
                        .GetByStoreAndProductAsync(orderStoreId.Value, item.ProductId) : null;
                    if (inventory != null && orderStoreId.HasValue)
                    {
                        inventory.Stock -= item.Quantity;
                        if (inventory.Stock < 0) inventory.Stock = 0;
                        inventory.UpdatedAt = now;
                        _storeInventoryRepository.Update(inventory);
                    }
                }

                await _saleService.CreateSaleFromOrderAsync(order, null);
            }

            await _unitOfWork.SaveChangesAsync();

            return MapOrder(order);
        }
        catch
        {
            throw;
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
