using ArggonStores.Application.Common;
using ArggonStores.Application.Orders;
using ArggonStores.Shared.Products;
using ArggonStores.Application.Sales;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Orders;

public class OrderService : IOrderService
{
    private const int MaxReceiptNumberingAttempts = 3;

    // bug-storefront-order-post-500-races-cart-upsert-xmin-delete: one conflict
    // is absorbed with a fresh re-read; a conflict that survives the retry
    // budget is a typed conflict, never a 500.
    private const int MaxCartSaveAttempts = 2;

    private readonly IOrderRepository _orderRepository;
    private readonly ISaleRepository _saleRepository;
    private readonly IStoreInventoryRepository _storeInventoryRepository;
    private readonly IStockMovementRepository _stockMovementRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICartRepository _cartRepository;
    private readonly ISaleService _saleService;
    private readonly IStockVersionService _stockVersionService;
    private readonly IOrderChangedPublisher _orderChangedPublisher;
    private readonly IDbExceptionInspector _dbExceptionInspector;

    private sealed record ProductAvailability(Guid ProductId, decimal AvailableStock);

    public OrderService(
        IOrderRepository orderRepository,
        ISaleRepository saleRepository,
        IStoreInventoryRepository storeInventoryRepository,
        IStockMovementRepository stockMovementRepository,
        IUnitOfWork unitOfWork,
        ICartRepository cartRepository,
        ISaleService saleService,
        IStockVersionService stockVersionService,
        IOrderChangedPublisher orderChangedPublisher,
        IDbExceptionInspector dbExceptionInspector)
    {
        _orderRepository = orderRepository;
        _saleRepository = saleRepository;
        _storeInventoryRepository = storeInventoryRepository;
        _stockMovementRepository = stockMovementRepository;
        _unitOfWork = unitOfWork;
        _cartRepository = cartRepository;
        _saleService = saleService;
        _stockVersionService = stockVersionService;
        _orderChangedPublisher = orderChangedPublisher;
        _dbExceptionInspector = dbExceptionInspector;
    }

    public async Task<EcommerceOrderDto> CreateOrderAsync(CreateOrderRequest request, Guid storeId, Guid? customerId = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.CustomerName))
        {
            throw new DomainValidationException("Customer name is required.");
        }

        if (string.IsNullOrWhiteSpace(request.CustomerEmail))
        {
            throw new DomainValidationException("Customer email is required.");
        }

        // The cart re-upsert path can commit between this method's cart read and
        // its guarded cart DELETE: the DELETE is guarded by the cart row's xmin
        // (EcommerceCart.Version), so a committed upsert makes it match 0 rows
        // and EF raises DbUpdateConcurrencyException
        // (bug-storefront-order-post-500-races-cart-upsert-xmin-delete). The
        // retry re-reads the cart from scratch, which re-runs every invariant —
        // a cart that no longer supports an order surfaces through its usual
        // typed exception (not-found, empty, out of stock) instead of a masked
        // success. A conflict that survives the retry budget is a typed
        // conflict (HTTP 409), never a 500.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await CreateOrderFromCartAsync(request, storeId, customerId, cancellationToken);
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxCartSaveAttempts)
            {
                // The failed save left the staged order graph and cart delete in
                // the change tracker; drop them so the retry inserts a clean
                // graph (same recovery as the receipt-number collision retries).
                _unitOfWork.ClearChangeTracker();
            }
            catch (DbUpdateConcurrencyException ex)
            {
                throw new CartConcurrencyException(
                    "The cart was modified while creating the order. Please review your cart and try again.",
                    ex);
            }
        }
    }

    private async Task<EcommerceOrderDto> CreateOrderFromCartAsync(CreateOrderRequest request, Guid storeId, Guid? customerId, CancellationToken cancellationToken)
    {
        var cart = await _cartRepository.GetWithItemsAsync(request.CartId, cancellationToken);

        if (cart is null || cart.StoreId != storeId)
        {
            throw new CartNotFoundException("Cart not found.");
        }

        if (cart.Items.Count == 0)
        {
            throw new DomainValidationException("Cart is empty.");
        }

        var productIds = cart.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await GetProductAvailabilityAsync(productIds, cart.StoreId, cancellationToken);

        foreach (var item in cart.Items)
        {
            if (!products.TryGetValue(item.ProductId, out var product) || product.AvailableStock < item.Quantity)
            {
                throw new DomainValidationException($"Product {item.ProductName} is no longer available in the requested quantity.");
            }
        }

        var now = DateTime.UtcNow;

        // task-pickup-cash-payment: the checkout states how the customer pays.
        // Card (default/legacy bodies without the field) keeps the MercadoPago
        // flow untouched; Cash is collected at the counter and is only offered
        // for Pickup, so a Cash+Delivery request is a validation error.
        if (!Enum.TryParse<PaymentMethod>(request.PaymentMethod, ignoreCase: true, out var paymentMethod))
        {
            throw new DomainValidationException($"Unsupported payment method: {request.PaymentMethod}");
        }

        if (!Enum.TryParse<FulfillmentMethod>(request.FulfillmentMethod, ignoreCase: true, out var fulfillmentMethod))
        {
            throw new DomainValidationException($"Unsupported fulfillment method: {request.FulfillmentMethod}");
        }

        if (paymentMethod == PaymentMethod.Cash && fulfillmentMethod != FulfillmentMethod.Pickup)
        {
            throw new DomainValidationException("El pago en efectivo solo está disponible para retiro en tienda.");
        }

        var order = new EcommerceOrder(
            Guid.NewGuid(),
            cart.StoreId,
            cart.Id,
            GenerateOrderToken(),
            request.CustomerName.Trim(),
            request.CustomerEmail.Trim(),
            string.IsNullOrWhiteSpace(request.CustomerPhone) ? null : request.CustomerPhone.Trim(),
            fulfillmentMethod,
            request.ShippingAddressLine1,
            request.ShippingAddressLine2,
            request.City,
            request.StateOrProvince,
            request.PostalCode,
            request.Notes,
            cart.SubTotal,
            cart.TaxTotal,
            cart.Total,
            now,
            paymentMethod: paymentMethod);

        // Customer linkage (openspec add-customer-checkout-profile): stamped from the
        // controller's authenticated claims, never from client-supplied request data.
        // Guest checkout (customerId null) is unchanged.
        if (customerId.HasValue)
        {
            order.SetCustomer(customerId.Value);
        }

        order.Items = cart.Items.Select(item => new EcommerceOrderItem(
            Guid.NewGuid(),
            item.ProductId,
            item.ProductName,
            item.Barcode,
            item.UnitPrice,
            item.Quantity,
            item.TaxRate,
            item.LineSubTotal,
            item.LineTaxTotal,
            item.LineTotal)).ToList();
        // task-pickup-cash-payment: cash orders are collected at the store
        // counter through the POS — they carry no MercadoPago transaction, so
        // no payment preference can ever exist for them. Card orders keep the
        // pending MercadoPago transaction exactly as before.
        if (paymentMethod == PaymentMethod.Card)
        {
            order.PaymentTransactions =
            [
                new PaymentTransaction(
                    Guid.NewGuid(),
                    order.Id,
                    "MercadoPago",
                    cart.Total,
                    PaymentStatus.Pending,
                    now)
            ];
        }

        await _orderRepository.AddAsync(order, cancellationToken);
        _cartRepository.Remove(cart);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _orderChangedPublisher.PublishAsync(order.StoreId, order.Id, order.Status.ToString(), cancellationToken);

        return MapOrder(order);
    }

    private async Task<Dictionary<Guid, ProductAvailability>> GetProductAvailabilityAsync(
        IReadOnlyCollection<Guid> productIds,
        Guid storeId,
        CancellationToken cancellationToken)
    {
        var productIdList = productIds.ToList();

        var inventories = await _storeInventoryRepository.GetByStoreProductIdsAsync(storeId, productIdList, cancellationToken);

        return inventories
            .GroupBy(si => si.ProductId)
            .Select(g => new ProductAvailability(g.Key, g.Sum(si => si.Stock)))
            .ToDictionary(p => p.ProductId);
    }

    public async Task<EcommerceOrderDto?> GetOrderByIdAsync(Guid id, Guid? storeId = null, CancellationToken cancellationToken = default)
    {
        var order = await _orderRepository.GetWithItemsAsync(id, cancellationToken);

        if (order is null || (storeId.HasValue && order.StoreId != storeId.Value))
        {
            return null;
        }

        return MapOrder(order);
    }

    public async Task<EcommerceOrder?> GetOrderEntityByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var order = await _orderRepository.GetWithItemsAsync(id, cancellationToken);
        if (order is null) return null;
        var orderWithTransactions = await _orderRepository.GetWithTransactionsAsync(id, cancellationToken);
        if (orderWithTransactions is not null)
        {
            order.PaymentTransactions = orderWithTransactions.PaymentTransactions;
        }
        return order;
    }

    public async Task<EcommerceOrderDto?> GetOrderByTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var order = await _orderRepository.GetByTokenAsync(token, cancellationToken);
        if (order is null) return null;
        var orderWithItems = await _orderRepository.GetWithItemsAsync(order.Id, cancellationToken);
        return orderWithItems is null ? null : MapOrder(orderWithItems);
    }

    public async Task<EcommerceOrder?> GetOrderEntityByTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var order = await _orderRepository.GetByTokenAsync(token, cancellationToken);
        if (order is null) return null;
        var orderWithItems = await _orderRepository.GetWithItemsAsync(order.Id, cancellationToken);
        if (orderWithItems is not null)
        {
            order.Items = orderWithItems.Items;
        }
        var orderWithTransactions = await _orderRepository.GetWithTransactionsAsync(order.Id, cancellationToken);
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
        FulfillmentMethod? fulfillmentMethod = null,
        CancellationToken cancellationToken = default)
    {
        var (items, totalCount) = await _orderRepository.GetOrdersPaginatedAsync(
            status, page, pageSize, storeId, cancellationToken);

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

    public async Task<EcommerceOrderDto> UpdateOrderStatusAsync(Guid id, string newStatusValue, string? processedByUserId, Guid? storeId = null, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        Guid? parsedProcessedByUserId = processedByUserId != null && Guid.TryParse(processedByUserId, out var parsedUserId)
            ? parsedUserId
            : null;

        var order = await _orderRepository.GetWithItemsAsync(id, cancellationToken);

        if (order is null || (storeId.HasValue && order.StoreId != storeId.Value))
        {
            throw new OrderNotFoundException("Order not found.");
        }

        if (!Enum.TryParse<EcommerceOrderStatus>(newStatusValue, true, out var newStatus))
        {
            throw new InvalidStatusException("Invalid status value.");
        }

        var oldStatus = order.Status;
        var orderStoreId = order.StoreId;
        var stockMutated = false;

        Dictionary<Guid, StoreInventory>? inventoryByProduct = null;

        if (newStatus == EcommerceOrderStatus.Paid && oldStatus != EcommerceOrderStatus.Paid)
        {
            var productIds = order.Items.Select(i => i.ProductId).Distinct().ToList();
            var inventories = await _storeInventoryRepository.GetByStoreProductIdsAsync(orderStoreId, productIds, cancellationToken);
            inventoryByProduct = inventories.ToDictionary(i => i.ProductId);

            foreach (var item in order.Items)
            {
                if (!inventoryByProduct.TryGetValue(item.ProductId, out var inventory) || inventory.Stock < item.Quantity)
                {
                    throw new InsufficientStockException($"Insufficient stock for product {item.ProductName}.");
                }
            }
        }

        if (newStatus == EcommerceOrderStatus.Paid && oldStatus != EcommerceOrderStatus.Paid)
        {
            stockMutated = true;

            var deductionStoreId = orderStoreId;
            try
            {
                // Receipt numbering inside CreateSaleFromOrderAsync (COUNT + 1) is
                // only partially serialized: the inventory row locks taken by
                // TryDeductStockAtomicallyAsync order sales touching the same
                // products, but same-store orders on disjoint products can still
                // race and both compute the same receipt number. The loser hits
                // the (StoreId, ReceiptNumber) unique index at save time; retry
                // with a freshly read count inside a fresh transaction (bounded
                // attempts) before surfacing a typed conflict (HTTP 409).
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
                        {
                            order.TransitionTo(newStatus);
                            order.SetProcessedBy(processedByUserId);

                            foreach (var item in order.Items.OrderBy(i => i.ProductId))
                            {
                                var deducted = await _storeInventoryRepository.TryDeductStockAtomicallyAsync(deductionStoreId, item.ProductId, item.Quantity, ct);
                                if (!deducted)
                                {
                                    throw new InsufficientStockException($"Insufficient stock for product {item.ProductName}.");
                                }
                            }

                            await _saleService.CreateSaleFromOrderAsync(order, processedByUserId, ct);

                            return true;
                        }, cancellationToken);

                        break;
                    }
                    catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex) && attempt < MaxReceiptNumberingAttempts)
                    {
                        // The transaction rolled back: drop every tracked (never
                        // persisted) entity so the retry inserts a clean graph,
                        // then re-attach the mutated order so the status
                        // transition still persists, and re-read the receipt
                        // count on the next attempt.
                        _unitOfWork.ClearChangeTracker();
                        _orderRepository.Update(order);
                    }
                }
            }
            catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex))
            {
                // Retry budget exhausted: the receipt number stayed contested
                // for every attempt. Typed conflict, mapped to HTTP 409 —
                // never a 500.
                throw new ReceiptNumberConflictException(
                    "No se pudo asignar un número de recibo único después de varios intentos. Reintente la operación.", ex);
            }
        }
        else
        {
            order.TransitionTo(newStatus);
            order.SetProcessedBy(processedByUserId);

            if (newStatus == EcommerceOrderStatus.Cancelled
                && (oldStatus == EcommerceOrderStatus.Paid || oldStatus == EcommerceOrderStatus.Fulfilled))
            {
                stockMutated = true;

                foreach (var item in order.Items)
                {
                    var inventory = await _storeInventoryRepository.GetByStoreAndProductAsync(orderStoreId, item.ProductId, cancellationToken);
                    if (inventory != null)
                    {
                        inventory.RestoreStock(item.Quantity);
                        _storeInventoryRepository.Update(inventory);

                        await _stockMovementRepository.AddAsync(new StockMovement
                        {
                            Id = Guid.NewGuid(),
                            ProductId = item.ProductId,
                            StoreId = orderStoreId,
                            Quantity = item.Quantity,
                            Type = MovementType.Inbound,
                            CreatedAt = now,
                            UserId = parsedProcessedByUserId,
                            Notes = $"Order {order.OrderToken} cancelled"
                        }, cancellationToken);
                    }
                }

                var sale = await _saleRepository.GetByExternalIdAsync(order.Id, cancellationToken);
                if (sale is not null && sale.Status == SaleStatus.Completed)
                {
                    sale.Void();
                    _saleRepository.Update(sale);
                }
            }

            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        if (stockMutated)
        {
            await _stockVersionService.BumpAsync(orderStoreId, cancellationToken);
        }

        await _orderChangedPublisher.PublishAsync(order.StoreId, order.Id, order.Status.ToString(), cancellationToken);

        return MapOrder(order);
    }

    public async Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string paymentStatus, CancellationToken cancellationToken = default)
    {
        return await UpdatePaymentStatusAsync(orderId, null, paymentStatus, cancellationToken);
    }

    public async Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string? providerReference, string paymentStatus, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var order = await _orderRepository.GetWithTransactionsAsync(orderId, cancellationToken);

        if (order is null)
        {
            throw new OrderNotFoundException("Order not found.");
        }

        var orderWithItems = await _orderRepository.GetWithItemsAsync(orderId, cancellationToken);
        if (orderWithItems is not null)
        {
            order.Items = orderWithItems.Items;
        }

        var mappedPaymentStatus = MapPaymentStatus(paymentStatus);

        var paymentTransaction = order.PaymentTransactions.SingleOrDefault();
        if (paymentTransaction is null)
        {
            throw new DomainValidationException("Payment transaction not found.");
        }

        var wasPaid = order.Status == EcommerceOrderStatus.Paid;
        var stockMutated = false;

        if (mappedPaymentStatus == PaymentStatus.Paid && !wasPaid)
        {
            stockMutated = true;

            var deductionStoreId = order.StoreId;

            try
            {
                // Same bounded retry as the order-status path: receipt numbering
                // inside CreateSaleFromOrderAsync can lose the
                // (StoreId, ReceiptNumber) unique index race to a concurrent
                // same-store conversion; retry with a freshly read count before
                // surfacing a typed conflict.
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
                        {
                            order.ApplyPaymentStatus(mappedPaymentStatus, now);

                            paymentTransaction.UpdatePaymentStatus(mappedPaymentStatus, providerReference, now);

                            foreach (var item in order.Items.OrderBy(i => i.ProductId))
                            {
                                var deducted = await _storeInventoryRepository.TryDeductStockAtomicallyAsync(deductionStoreId, item.ProductId, item.Quantity, ct);
                                if (!deducted)
                                {
                                    throw new InsufficientStockException($"Insufficient stock for product {item.ProductName}.");
                                }
                            }

                            await _saleService.CreateSaleFromOrderAsync(order, null, ct);

                            return true;
                        }, cancellationToken);

                        break;
                    }
                    catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex) && attempt < MaxReceiptNumberingAttempts)
                    {
                        // The transaction rolled back: drop every tracked (never
                        // persisted) entity so the retry inserts a clean graph,
                        // then re-attach the mutated order graph (order +
                        // payment transaction) so the payment state still
                        // persists, and re-read the receipt count next attempt.
                        _unitOfWork.ClearChangeTracker();
                        _orderRepository.Update(order);
                    }
                }
            }
            catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex))
            {
                // Retry budget exhausted: typed conflict, mapped to HTTP 409 at
                // HTTP entry points — never a 500.
                throw new ReceiptNumberConflictException(
                    "No se pudo asignar un número de recibo único después de varios intentos. Reintente la operación.", ex);
            }
        }
        else
        {
            order.ApplyPaymentStatus(mappedPaymentStatus, now);

            paymentTransaction.UpdatePaymentStatus(mappedPaymentStatus, providerReference, now);

            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        if (stockMutated)
        {
            await _stockVersionService.BumpAsync(order.StoreId, cancellationToken);
        }

        await _orderChangedPublisher.PublishAsync(order.StoreId, order.Id, order.Status.ToString(), cancellationToken);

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
            PaymentMethod = order.PaymentMethod.ToString(),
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
            _ => throw new InvalidStatusException("Invalid payment status value.")
        };
    }

    private static string GenerateOrderToken()
    {
        return Guid.NewGuid().ToString("N");
    }
}
