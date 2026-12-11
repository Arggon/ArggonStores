using ArggonStores.Application.Common;
using ArggonStores.Application.Orders;
using ArggonStores.Shared.Products;
using ArggonStores.Application.Sales;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Application.Privacy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Application.Orders;

public class OrderService : IOrderService
{
    private const int MaxReceiptNumberingAttempts = 3;

    public const int AttentionHistoryLimit = OrderAttentionHistoryDto.Limit;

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
    private readonly ITaxPolicy? _taxPolicy;
    private readonly ITenantContext _tenantContext;
    private readonly IInternationalTransferConsentService _dataTransferConsent;
    private readonly IDataTransferConsentRepository _dataTransferConsents;
    private readonly ILogger<OrderService> _logger;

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
        IDbExceptionInspector dbExceptionInspector,
        ITenantContext tenantContext,
        IInternationalTransferConsentService dataTransferConsent,
        IDataTransferConsentRepository dataTransferConsents,
        ITaxPolicy? taxPolicy = null,
        ILogger<OrderService>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(tenantContext);
        _logger = logger ?? NullLogger<OrderService>.Instance;
        _tenantContext = tenantContext;
        _dataTransferConsent = dataTransferConsent;
        _dataTransferConsents = dataTransferConsents;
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
        _taxPolicy = taxPolicy;
    }

    public async Task<EcommerceOrderDto> CreateOrderAsync(
        CreateOrderRequest request,
        Guid storeId,
        Guid? customerId = null,
        string? ipAddress = null,
        string? userAgent = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.CustomerName))
        {
            throw new DomainValidationException("Customer name is required.");
        }

        if (string.IsNullOrWhiteSpace(request.CustomerEmail))
        {
            throw new DomainValidationException("Customer email is required.");
        }

        if (_dataTransferConsent.Reject(request.DataTransferConsentVersion) is { } consentRejection)
        {
            throw new DataTransferConsentRequiredException(consentRejection.Code, consentRejection.Message);
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await CreateOrderFromCartAsync(request, storeId, customerId, ipAddress, userAgent, cancellationToken);
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxCartSaveAttempts)
            {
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

    private async Task<EcommerceOrderDto> CreateOrderFromCartAsync(
        CreateOrderRequest request,
        Guid storeId,
        Guid? customerId,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken)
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

        var taxesOff = _taxPolicy is { TaxesEnabled: false };
        var orderTaxTotal = taxesOff ? 0m : cart.TaxTotal;
        var orderTotal = taxesOff ? cart.SubTotal : cart.Total;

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
            orderTaxTotal,
            orderTotal,
            now,
            paymentMethod: paymentMethod);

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
            taxesOff ? 0m : item.TaxRate,
            item.LineSubTotal,
            taxesOff ? 0m : item.LineTaxTotal,
            taxesOff ? item.LineSubTotal : item.LineTotal)).ToList();
        if (paymentMethod == PaymentMethod.Card)
        {
            order.PaymentTransactions =
            [
                new PaymentTransaction(
                    Guid.NewGuid(),
                    order.StoreId,
                    order.Id,
                    "MercadoPago",
                    orderTotal,
                    PaymentStatus.Pending,
                    now)
            ];
        }

        order.MarkStockReserved();

        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var item in order.Items.OrderBy(i => i.ProductId))
            {
                var deducted = await _storeInventoryRepository.TryDeductStockAtomicallyAsync(order.StoreId, item.ProductId, item.Quantity, ct);
                if (!deducted)
                {
                    throw new DomainValidationException($"Product {item.ProductName} is no longer available in the requested quantity.");
                }

                await _stockMovementRepository.AddAsync(new StockMovement
                {
                    Id = Guid.NewGuid(),
                    ProductId = item.ProductId,
                    StoreId = order.StoreId,
                    Quantity = item.Quantity,
                    Type = MovementType.Outbound,
                    CreatedAt = now,
                    UserId = null,
                    Notes = $"Order {order.OrderToken} reserved"
                }, ct);
            }

            await _orderRepository.AddAsync(order, ct);

            if (_dataTransferConsent.ForOrder(order.Id, order.StoreId, customerId, ipAddress, userAgent) is { } dataTransferConsent)
                _dataTransferConsents.Add(dataTransferConsent);

            _cartRepository.Remove(cart);
            await _unitOfWork.SaveChangesAsync(ct);

            return true;
        }, cancellationToken);

        await _stockVersionService.BumpAsync(order.StoreId, cancellationToken);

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
        var order = await _orderRepository.GetWithItemsAndTransactionsAsync(id, cancellationToken);

        if (order is null || (storeId.HasValue && order.StoreId != storeId.Value))
        {
            return null;
        }

        return MapStaffOrder(order);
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

        var storeId = await ResolveStoreIdByOrderTokenAsync(token, cancellationToken);
        if (storeId is null)
        {
            return null;
        }

        using (_tenantContext.RunAs(storeId.Value, "storefront-order-by-token"))
        {
            var order = await _orderRepository.GetByTokenAsync(token, cancellationToken);
            if (order is null) return null;
            var orderWithItems = await _orderRepository.GetWithItemsAsync(order.Id, cancellationToken);
            return orderWithItems is null ? null : MapOrder(orderWithItems);
        }
    }

    public async Task<EcommerceOrder?> GetOrderEntityByTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var storeId = await ResolveStoreIdByOrderTokenAsync(token, cancellationToken);
        if (storeId is null)
        {
            return null;
        }

        using (_tenantContext.RunAs(storeId.Value, "storefront-order-by-token"))
        {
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
    }

    public async Task<Guid?> ResolveStoreIdByOrderTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        using (_tenantContext.RunAsPlatform("storefront-order-token-resolve-store"))
        {
            return await _orderRepository.FindStoreIdByOrderTokenAsync(token, cancellationToken);
        }
    }

    public async Task<PaginatedResponse<EcommerceOrderDto>> GetOrdersAsync(
        string? status,
        int page,
        int pageSize,
        Guid? storeId = null,
        FulfillmentMethod? fulfillmentMethod = null,
        CancellationToken cancellationToken = default)
    {
        (page, pageSize) = Pagination.Normalize(page, pageSize);
        var (items, totalCount) = await _orderRepository.GetOrdersPaginatedAsync(
            status, page, pageSize, storeId, cancellationToken);

        if (fulfillmentMethod.HasValue)
        {
            items = items.Where(o => o.FulfillmentMethod == fulfillmentMethod.Value).ToList();
        }

        return new PaginatedResponse<EcommerceOrderDto>
        {
            Items = items.Select(MapStaffOrder).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<PaginatedResponse<EcommerceOrderDto>> GetNeedsAttentionOrdersAsync(int page, int pageSize, Guid? storeId, CancellationToken cancellationToken = default)
    {
        (page, pageSize) = Pagination.Normalize(page, pageSize);
        var (items, totalCount) = await _orderRepository.GetNeedsAttentionPaginatedAsync(page, pageSize, storeId, cancellationToken);

        return new PaginatedResponse<EcommerceOrderDto>
        {
            Items = items.Select(MapStaffOrder).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    private static bool SameInstant(DateTime? stored, DateTimeOffset expected)
    {
        if (stored is null)
        {
            return false;
        }

        var storedUtc = stored.Value.Kind == DateTimeKind.Local
            ? stored.Value.ToUniversalTime()
            : DateTime.SpecifyKind(stored.Value, DateTimeKind.Utc);
        return storedUtc.Ticks / 10 == expected.UtcDateTime.Ticks / 10;
    }

    public async Task<List<OrderAttentionHistoryDto>?> GetAttentionHistoryAsync(Guid orderId, Guid storeId, bool includeAdminFields, CancellationToken cancellationToken = default)
    {
        if (await _orderRepository.GetByIdAsync(orderId, cancellationToken) is not { } order || order.StoreId != storeId)
        {
            return null;
        }

        var rows = await _orderRepository.GetAttentionHistoryAsync(orderId, storeId, AttentionHistoryLimit, cancellationToken);

        return rows.Select(r => new OrderAttentionHistoryDto
        {
            Event = r.Entry.Event.ToString(),
            Reason = r.Entry.Reason.ToString(),
            PaymentId = includeAdminFields ? r.Entry.ProviderPaymentId : null,
            At = DateTime.SpecifyKind(r.Entry.CreatedAt, DateTimeKind.Utc),
            ResolvedByUserId = includeAdminFields ? r.Entry.ResolvedBy : null,
            ResolvedByName = includeAdminFields ? r.ResolvedByName : null,
        }).ToList();
    }

    public Task<int> CountNeedsAttentionAsync(Guid? storeId, CancellationToken cancellationToken = default) =>
        _orderRepository.CountNeedsAttentionAsync(storeId, cancellationToken);

    public async Task<EcommerceOrderDto> ResolveAttentionAsync(
        Guid orderId,
        Guid storeId,
        Guid resolvedBy,
        OrderAttentionReason expectedReason,
        DateTimeOffset expectedRaisedAt,
        IReadOnlyList<PartialRefundStockRestoreLine>? stockRestores = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        EcommerceOrder? order = null;
        OrderAttentionReason resolvedReason = OrderAttentionReason.None;
        var alreadyResolved = false;
        var stockMutated = false;

        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            _unitOfWork.ClearChangeTracker();
            stockMutated = false;

            var committed = await _orderRepository.LockStatusForUpdateInStoreAsync(orderId, storeId, ct);
            if (committed is null)
            {
                throw new OrderNotFoundException("Order not found.");
            }

            order = await ReloadWithItemsAndTransactionsAsync(orderId, ct);
            if (order.StoreId != storeId)
            {
                throw new OrderNotFoundException("Order not found.");
            }

            var sameFlag = order.AttentionReason == expectedReason && SameInstant(order.AttentionRaisedAt, expectedRaisedAt);
            if (!order.NeedsAttention && sameFlag && order.AttentionResolvedAt is not null)
            {
                alreadyResolved = true;
                return true;
            }

            if (!order.NeedsAttention)
            {
                throw new OrderConcurrencyException("El pedido no tiene una alerta activa.");
            }

            if (!sameFlag)
            {
                throw new OrderConcurrencyException("La alerta del pedido cambió. Actualizá el pedido y revisala antes de resolverla.");
            }

            resolvedReason = order.AttentionReason;
            if (!order.ResolveAttention(resolvedBy, now))
            {
                throw new OrderConcurrencyException("El pedido no tiene una alerta activa.");
            }

            _orderRepository.AddAttentionHistory(OrderAttentionHistory.Resolved(order, resolvedReason, resolvedBy, now));

            stockMutated = await ApplyPartialRefundStockRestoresAsync(
                order, storeId, resolvedBy, resolvedReason, stockRestores, now, ct);

            await _unitOfWork.SaveChangesAsync(ct);
            return true;
        }, cancellationToken);

        if (alreadyResolved)
        {
            return MapStaffOrder(order!);
        }

        _logger.LogWarning(
            "AUDIT order-attention-resolved: order {OrderId} store {StoreId} resolved {ResolvedReason} by user {ResolvedBy} at {ResolvedAt:o}.",
            order!.Id,
            order.StoreId,
            resolvedReason,
            resolvedBy,
            now);

        if (stockMutated)
        {
            await _stockVersionService.BumpAsync(order.StoreId, cancellationToken);
        }

        await _orderChangedPublisher.PublishAsync(order.StoreId, order.Id, order.Status.ToString(), cancellationToken);

        return MapStaffOrder(order);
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

        if (newStatus == EcommerceOrderStatus.Paid && oldStatus != EcommerceOrderStatus.Paid && !order.StockReserved)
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
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
                        {
                            _unitOfWork.ClearChangeTracker();

                            await EnsureStatusUnchangedUnderLockAsync(id, deductionStoreId, oldStatus, ct);

                            order = await _orderRepository.GetWithItemsAsync(id, ct)
                                ?? throw new OrderConcurrencyException("El pedido fue modificado por otra operación. Reintentá.");

                            order.TransitionTo(newStatus);
                            order.SetProcessedBy(processedByUserId);

                            var reservationConsumed = await DeductUnlessReservedAsync(order, deductionStoreId, ct);

                            if (reservationConsumed && parsedProcessedByUserId.HasValue)
                            {
                                await _stockMovementRepository.AssignUserToReservationMovementsAsync(order.StoreId, order.OrderToken, parsedProcessedByUserId.Value, ct);
                            }

                            await _saleService.CreateSaleFromOrderAsync(order, processedByUserId, reservationConsumed, ct);

                            return true;
                        }, cancellationToken);

                        break;
                    }
                    catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex) && !IsDuplicateOrderSale(ex) && attempt < MaxReceiptNumberingAttempts)
                    {
                        _unitOfWork.ClearChangeTracker();
                    }
                }
            }
            catch (Exception ex) when (IsConcurrentOrderWrite(ex))
            {
                return await ResolveConcurrentPaidTransitionAsync(order.Id, ex, cancellationToken);
            }
            catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex))
            {
                throw new ReceiptNumberConflictException(
                    "No se pudo asignar un número de recibo único después de varios intentos. Reintentá la operación.", ex);
            }
        }
        else
        {
            stockMutated = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                _unitOfWork.ClearChangeTracker();

                var committed = await _orderRepository.LockStatusForUpdateAsync(id, orderStoreId, ct);
                ThrowIfStatusMoved(committed, oldStatus);

                order = await _orderRepository.GetWithItemsAsync(id, ct)
                    ?? throw new OrderConcurrencyException("El pedido fue modificado por otra operación. Reintentá.");

                order.TransitionTo(newStatus);
                order.SetProcessedBy(processedByUserId);

                var mutated = false;

                if (newStatus == EcommerceOrderStatus.Cancelled
                    && (oldStatus == EcommerceOrderStatus.Paid || oldStatus == EcommerceOrderStatus.Fulfilled))
                {
                    mutated = true;

                    await RestoreOrderStockOnceAsync(order, orderStoreId, parsedProcessedByUserId, now, $"Order {order.Id} cancelled", ct);

                    var sale = await _saleRepository.GetByExternalIdAsync(order.Id, ct);
                    if (sale is not null && sale.Status == SaleStatus.Completed)
                    {
                        sale.Void();
                        _saleRepository.Update(sale);
                    }
                }

                if (newStatus == EcommerceOrderStatus.Cancelled
                    && oldStatus == EcommerceOrderStatus.PendingPayment
                    && order.StockReserved)
                {
                    mutated = await ReleaseReservationAsync(order, parsedProcessedByUserId, now, "cancelled", ct);
                }

                await _unitOfWork.SaveChangesAsync(ct);
                return mutated;
            }, cancellationToken);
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

    public Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string? providerReference, string paymentStatus, CancellationToken cancellationToken = default)
    {
        return UpdatePaymentStatusAsync(orderId, providerReference, paymentStatus, null, cancellationToken);
    }

    public async Task<EcommerceOrderDto> UpdatePaymentStatusAsync(Guid orderId, string? providerPaymentId, string paymentStatus, string? providerStatus, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var paymentId = string.IsNullOrWhiteSpace(providerPaymentId) ? null : providerPaymentId.Trim();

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

        if (order.PaymentTransactions.Count == 0)
        {
            throw new DomainValidationException("Payment transaction not found.");
        }

        var expectedStatus = order.Status;
        var stockMutated = false;
        var audit = new List<AttentionAuditEntry>();

        if (mappedPaymentStatus == PaymentStatus.Paid && expectedStatus == EcommerceOrderStatus.Cancelled)
        {
            await FlagPaidAfterCancellationAsync(orderId, paymentId, providerStatus, now, cancellationToken);
        }

        if (mappedPaymentStatus == PaymentStatus.Paid
            && expectedStatus is EcommerceOrderStatus.Paid or EcommerceOrderStatus.Fulfilled)
        {
            return await RecordPaymentOnPaidOrderAsync(orderId, paymentId, providerStatus, now, cancellationToken);
        }

        if (mappedPaymentStatus == PaymentStatus.Paid)
        {
            stockMutated = true;

            var deductionStoreId = order.StoreId;
            var outcome = PaidOutcome.Paid;

            try
            {
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
                        {
                            _unitOfWork.ClearChangeTracker();
                            audit.Clear();

                            var committed = await _orderRepository.LockStatusForUpdateAsync(orderId, deductionStoreId, ct);
                            if (committed == EcommerceOrderStatus.Cancelled)
                            {
                                order = await RecordPaidAfterCancellationUnderLockAsync(orderId, paymentId, providerStatus, now, audit, ct);
                                outcome = PaidOutcome.PaidAfterCancellation;
                                return true;
                            }

                            if (committed is EcommerceOrderStatus.Paid or EcommerceOrderStatus.Fulfilled)
                            {
                                order = await RecordAdditionalPaidPaymentUnderLockAsync(orderId, paymentId, providerStatus, now, audit, ct);
                                outcome = PaidOutcome.AlreadyPaid;
                                return true;
                            }

                            ThrowIfStatusMoved(committed, expectedStatus);

                            order = await ReloadWithItemsAndTransactionsAsync(orderId, ct);

                            order.ApplyPaymentStatus(mappedPaymentStatus, now);

                            RecordProviderPayment(order, paymentId, mappedPaymentStatus, providerStatus, now);

                            var reservationConsumed = await DeductUnlessReservedAsync(order, deductionStoreId, ct);

                            await _saleService.CreateSaleFromOrderAsync(order, null, reservationConsumed, ct);

                            outcome = PaidOutcome.Paid;
                            return true;
                        }, cancellationToken);

                        break;
                    }
                    catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex) && !IsDuplicateOrderSale(ex) && !IsDuplicateProviderPayment(ex) && attempt < MaxReceiptNumberingAttempts)
                    {
                        _unitOfWork.ClearChangeTracker();
                    }
                }
            }
            catch (Exception ex) when (IsConcurrentOrderWrite(ex))
            {
                return await ResolveConcurrentPaidTransitionAsync(order.Id, ex, cancellationToken);
            }
            catch (DbUpdateException ex) when (IsDuplicateProviderPayment(ex))
            {
                throw new DuplicateProviderPaymentException(paymentId, ex);
            }
            catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex))
            {
                throw new ReceiptNumberConflictException(
                    "No se pudo asignar un número de recibo único después de varios intentos. Reintentá la operación.", ex);
            }

            WriteAttentionAudit(audit);

            if (outcome == PaidOutcome.PaidAfterCancellation)
            {
                await PublishAttentionRaisedAsync(audit, EcommerceOrderStatus.Cancelled, cancellationToken);
                throw PaidAfterCancellation(orderId, paymentId);
            }

            if (outcome == PaidOutcome.AlreadyPaid)
            {
                stockMutated = false;
            }
        }
        else
        {
            try
            {
                stockMutated = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    _unitOfWork.ClearChangeTracker();

                    var committed = await _orderRepository.LockStatusForUpdateAsync(orderId, order.StoreId, ct);
                    ThrowIfStatusMoved(committed, expectedStatus);

                    order = await ReloadWithItemsAndTransactionsAsync(orderId, ct);

                    order.ApplyPaymentStatus(mappedPaymentStatus, now);

                    RecordProviderPayment(order, paymentId, mappedPaymentStatus, providerStatus, now);

                    var released = mappedPaymentStatus == PaymentStatus.Failed && order.StockReserved
                        && await ReleaseReservationAsync(order, null, now, "payment failed", ct);

                    await _unitOfWork.SaveChangesAsync(ct);
                    return released;
                }, cancellationToken);
            }
            catch (DbUpdateException ex) when (IsDuplicateProviderPayment(ex))
            {
                throw new DuplicateProviderPaymentException(paymentId, ex);
            }
        }

        if (stockMutated)
        {
            await _stockVersionService.BumpAsync(order.StoreId, cancellationToken);
        }

        await _orderChangedPublisher.PublishAsync(order.StoreId, order.Id, order.Status.ToString(), cancellationToken);

        return MapOrder(order);
    }

    public async Task<EcommerceOrderDto> ApplyPaymentReversalAsync(
        Guid orderId,
        string providerPaymentId,
        PaymentReversal reversal,
        string? providerStatus,
        decimal? refundedAmount,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(providerPaymentId))
        {
            throw new DomainValidationException("Provider payment id is required.");
        }

        var paymentId = providerPaymentId.Trim();
        var now = DateTime.UtcNow;
        var audit = new List<AttentionAuditEntry>();
        EcommerceOrder? order = null;
        string? ignored = null;
        var refunded = false;
        var autoResolved = false;

        var existing = await _orderRepository.GetWithItemsAsync(orderId, cancellationToken)
            ?? throw new OrderNotFoundException("Order not found.");
        var storeId = existing.StoreId;

        try
        {
            await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                _unitOfWork.ClearChangeTracker();
                audit.Clear();
                ignored = null;
                refunded = false;
                autoResolved = false;

                var committed = await _orderRepository.LockStatusForUpdateAsync(orderId, storeId, ct)
                    ?? throw new OrderNotFoundException("Order not found.");

                order = await ReloadWithItemsAndTransactionsAsync(orderId, ct);
                ignored = ApplyPaymentReversalUnderLock(order, committed, paymentId, reversal, providerStatus, refundedAmount, now, audit, out refunded, out autoResolved);

                if (refunded)
                {
                    var label = reversal == PaymentReversal.ChargedBack ? "chargeback" : "refund";
                    await RestoreOrderStockOnceAsync(order, order.StoreId, null, now, $"Order {order.Id} {label} (MercadoPago payment {paymentId})", ct);

                    var sale = await _saleRepository.GetByExternalIdAsync(order.Id, ct);
                    if (sale is not null && sale.Status == SaleStatus.Completed)
                    {
                        sale.Void();
                        _saleRepository.Update(sale);
                    }
                }

                await _unitOfWork.SaveChangesAsync(ct);
                return true;
            }, cancellationToken);
        }
        catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolationOn(ex, StockMovement.OrderStockRestoreUniqueIndexName))
        {
            throw new OrderConcurrencyException("El stock del pedido ya fue repuesto por otra operación. Reintentá.");
        }

        if (ignored is not null)
        {
            _logger.LogWarning(
                "Ignored MercadoPago {Reversal} for payment {ProviderPaymentId} on order {OrderId}: {Reason}",
                reversal,
                paymentId,
                orderId,
                ignored);
        }

        WriteAttentionAudit(audit);

        if (autoResolved)
        {
            _logger.LogWarning(
                "AUDIT order-attention-auto-resolved: order {OrderId} store {StoreId} resolved {ResolvedReason} automatically at {ResolvedAt:o}: MercadoPago {Reversal} of payment {ProviderPaymentId} on the cancelled order.",
                order!.Id,
                order.StoreId,
                OrderAttentionReason.RefundRequired,
                now,
                reversal,
                paymentId);
        }

        if (refunded)
        {
            _logger.LogWarning(
                "AUDIT order-refunded: order {OrderId} store {StoreId} moved to Refunded by MercadoPago {Reversal} of payment {ProviderPaymentId}; stock restored once at {StockRestoredAt:o}.",
                order!.Id,
                order.StoreId,
                reversal,
                paymentId,
                now);
            await _stockVersionService.BumpAsync(order.StoreId, cancellationToken);
        }

        if (refunded || autoResolved || audit.Count > 0)
        {
            await _orderChangedPublisher.PublishAsync(order!.StoreId, order.Id, order.Status.ToString(), cancellationToken);
        }

        return MapOrder(order!);
    }

    private string? ApplyPaymentReversalUnderLock(
        EcommerceOrder order,
        EcommerceOrderStatus committed,
        string paymentId,
        PaymentReversal reversal,
        string? providerStatus,
        decimal? refundedAmount,
        DateTime now,
        List<AttentionAuditEntry> audit,
        out bool refunded,
        out bool autoResolved)
    {
        refunded = false;
        autoResolved = false;

        var isFullReversal = reversal is PaymentReversal.Refunded or PaymentReversal.ChargedBack;

        var cancelledRefund = isFullReversal && committed == EcommerceOrderStatus.Cancelled;

        if (!cancelledRefund
            && committed is not (EcommerceOrderStatus.Paid or EcommerceOrderStatus.Fulfilled or EcommerceOrderStatus.Refunded))
        {
            return $"order is {committed}, not Paid.";
        }

        var row = order.PaymentTransactions.FirstOrDefault(t => IsSamePayment(t, paymentId));
        if (row is null)
        {
            return "the payment is not recorded on this order.";
        }

        var status = string.IsNullOrWhiteSpace(providerStatus) ? null : providerStatus.Trim();
        var sameStatus = string.Equals(row.ProviderStatus, status, StringComparison.OrdinalIgnoreCase);
        var sameAmount = refundedAmount is null || row.RefundedAmount == Math.Clamp(refundedAmount.Value, 0m, row.Amount);
        if (sameStatus && sameAmount && (!isFullReversal || row.Status == PaymentStatus.Refunded))
        {
            return "replayed notification (same provider status already recorded).";
        }

        var rowStatus = isFullReversal ? PaymentStatus.Refunded : row.Status;
        row.RecordProviderPayment(paymentId, rowStatus, status, now);
        if (isFullReversal)
        {
            row.RecordRefundedAmount(refundedAmount ?? row.Amount);
        }
        else if (refundedAmount is { } partial)
        {
            row.RecordRefundedAmount(partial);
        }

        var reason = reversal switch
        {
            PaymentReversal.ChargedBack => OrderAttentionReason.ChargedBack,
            PaymentReversal.Refunded => OrderAttentionReason.Refunded,
            PaymentReversal.InMediation => OrderAttentionReason.InMediation,
            _ => OrderAttentionReason.PartialRefund
        };

        if (cancelledRefund)
        {
            autoResolved = order.AutoResolveAttention(OrderAttentionReason.RefundRequired, now);
            return null;
        }

        if (isFullReversal && committed == EcommerceOrderStatus.Paid)
        {
            var stillPaidByOther = order.PaymentTransactions.Any(t =>
                !ReferenceEquals(t, row) && t.Status == PaymentStatus.Paid && HasProviderPaymentId(t));
            if (!stillPaidByOther)
            {
                refunded = order.MarkRefunded(now);
            }
        }

        RaiseAttention(order, reason, paymentId, now, audit);
        return null;
    }

    private bool IsDuplicateOrderSale(DbUpdateException ex) =>
        _dbExceptionInspector.IsUniqueViolationOn(ex, Sale.OrderIdUniqueIndexName)
        || _dbExceptionInspector.IsUniqueViolationOn(ex, Sale.ExternalIdUniqueIndexName);

    private bool IsConcurrentOrderWrite(Exception ex) =>
        ex is ConcurrentPaidTransitionException or DbUpdateConcurrencyException
        || (ex is DbUpdateException dbEx && IsDuplicateOrderSale(dbEx));

    private async Task EnsureStatusUnchangedUnderLockAsync(Guid orderId, Guid storeId, EcommerceOrderStatus expected, CancellationToken ct)
    {
        var committed = await _orderRepository.LockStatusForUpdateAsync(orderId, storeId, ct);
        ThrowIfStatusChanged(committed, expected);
    }

    private static void ThrowIfStatusChanged(EcommerceOrderStatus? committed, EcommerceOrderStatus expected)
    {
        if (committed is EcommerceOrderStatus.Paid or EcommerceOrderStatus.Fulfilled)
        {
            throw new ConcurrentPaidTransitionException();
        }

        if (committed is null || committed.Value != expected)
        {
            throw new OrderConcurrencyException("El pedido fue modificado por otra operación. Reintentá.");
        }
    }

    private static void ThrowIfStatusMoved(EcommerceOrderStatus? committed, EcommerceOrderStatus expected)
    {
        if (committed is null || committed.Value != expected)
        {
            throw new OrderConcurrencyException("El pedido fue modificado por otra operación. Reintentá.");
        }
    }

    private async Task<EcommerceOrder> ReloadWithItemsAndTransactionsAsync(Guid orderId, CancellationToken ct)
    {
        return await _orderRepository.GetWithItemsAndTransactionsAsync(orderId, ct)
            ?? throw new OrderConcurrencyException("El pedido fue modificado por otra operación. Reintentá.");
    }

    private enum PaidOutcome
    {
        Paid,
        AlreadyPaid,
        PaidAfterCancellation
    }

    private sealed record AttentionAuditEntry(
        Guid OrderId,
        Guid StoreId,
        OrderAttentionReason Raised,
        OrderAttentionReason Previous,
        OrderAttentionReason Stored,
        string? ProviderPaymentId,
        DateTime At);

    private bool IsDuplicateProviderPayment(DbUpdateException ex) =>
        _dbExceptionInspector.IsUniqueViolationOn(ex, PaymentTransaction.ProviderPaymentIdUniqueIndexName);

    private async Task<EcommerceOrderDto> RecordPaymentOnPaidOrderAsync(Guid orderId, string? paymentId, string? providerStatus, DateTime now, CancellationToken cancellationToken)
    {
        var audit = new List<AttentionAuditEntry>();
        EcommerceOrder? order = null;
        var outcome = PaidOutcome.AlreadyPaid;

        var existing = await _orderRepository.GetWithItemsAsync(orderId, cancellationToken)
            ?? throw new OrderNotFoundException("Order not found.");
        var storeId = existing.StoreId;

        try
        {
            await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                _unitOfWork.ClearChangeTracker();
                audit.Clear();

                var committed = await _orderRepository.LockStatusForUpdateAsync(orderId, storeId, ct);
                if (committed == EcommerceOrderStatus.Cancelled)
                {
                    order = await RecordPaidAfterCancellationUnderLockAsync(orderId, paymentId, providerStatus, now, audit, ct);
                    outcome = PaidOutcome.PaidAfterCancellation;
                    return true;
                }

                if (committed is not (EcommerceOrderStatus.Paid or EcommerceOrderStatus.Fulfilled))
                {
                    throw new OrderConcurrencyException("El pedido fue modificado por otra operación. Reintentá.");
                }

                order = await RecordAdditionalPaidPaymentUnderLockAsync(orderId, paymentId, providerStatus, now, audit, ct);
                outcome = PaidOutcome.AlreadyPaid;
                return true;
            }, cancellationToken);
        }
        catch (DbUpdateException ex) when (IsDuplicateProviderPayment(ex))
        {
            throw new DuplicateProviderPaymentException(paymentId, ex);
        }

        WriteAttentionAudit(audit);

        if (outcome == PaidOutcome.PaidAfterCancellation)
        {
            await PublishAttentionRaisedAsync(audit, EcommerceOrderStatus.Cancelled, cancellationToken);
            throw PaidAfterCancellation(orderId, paymentId);
        }

        if (audit.Count > 0)
        {
            await _orderChangedPublisher.PublishAsync(order!.StoreId, order.Id, order.Status.ToString(), cancellationToken);
        }

        return MapStaffOrder(order!);
    }

    private async Task<EcommerceOrder> RecordAdditionalPaidPaymentUnderLockAsync(
        Guid orderId,
        string? paymentId,
        string? providerStatus,
        DateTime now,
        List<AttentionAuditEntry> audit,
        CancellationToken ct)
    {
        var order = await ReloadWithItemsAndTransactionsAsync(orderId, ct);

        if (paymentId is null)
        {
            return order;
        }

        var alreadyPaidByOther = order.PaymentTransactions.Any(t =>
            t.Status == PaymentStatus.Paid && HasProviderPaymentId(t) && !IsSamePayment(t, paymentId));

        var isNewPaymentId = RecordProviderPayment(order, paymentId, PaymentStatus.Paid, providerStatus, now);

        if (isNewPaymentId && alreadyPaidByOther)
        {
            RaiseAttention(order, OrderAttentionReason.DoubleCharge, paymentId, now, audit);
        }

        await _unitOfWork.SaveChangesAsync(ct);
        return order;
    }

    private async Task<EcommerceOrder> RecordPaidAfterCancellationUnderLockAsync(
        Guid orderId,
        string? paymentId,
        string? providerStatus,
        DateTime now,
        List<AttentionAuditEntry> audit,
        CancellationToken ct)
    {
        var order = await ReloadWithItemsAndTransactionsAsync(orderId, ct);

        var isNewPaymentId = RecordProviderPayment(order, paymentId, PaymentStatus.Paid, providerStatus, now);
        if (isNewPaymentId || paymentId is null)
        {
            RaiseAttention(order, OrderAttentionReason.RefundRequired, paymentId, now, audit);
        }

        await _unitOfWork.SaveChangesAsync(ct);
        return order;
    }

    private async Task FlagPaidAfterCancellationAsync(Guid orderId, string? paymentId, string? providerStatus, DateTime now, CancellationToken cancellationToken)
    {
        var audit = new List<AttentionAuditEntry>();
        var existing = await _orderRepository.GetWithItemsAsync(orderId, cancellationToken)
            ?? throw new OrderNotFoundException("Order not found.");
        var storeId = existing.StoreId;
        try
        {
            await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                _unitOfWork.ClearChangeTracker();
                audit.Clear();
                var committed = await _orderRepository.LockStatusForUpdateAsync(orderId, storeId, ct);

                ThrowIfStatusMoved(committed, EcommerceOrderStatus.Cancelled);

                await RecordPaidAfterCancellationUnderLockAsync(orderId, paymentId, providerStatus, now, audit, ct);
                return true;
            }, cancellationToken);
        }
        catch (DbUpdateException ex) when (IsDuplicateProviderPayment(ex))
        {
            throw new DuplicateProviderPaymentException(paymentId, ex);
        }

        WriteAttentionAudit(audit);
        await PublishAttentionRaisedAsync(audit, EcommerceOrderStatus.Cancelled, cancellationToken);

        throw PaidAfterCancellation(orderId, paymentId);
    }

    private async Task PublishAttentionRaisedAsync(IReadOnlyList<AttentionAuditEntry> audit, EcommerceOrderStatus status, CancellationToken cancellationToken)
    {
        foreach (var entry in audit.DistinctBy(e => e.OrderId))
        {
            try
            {
                await _orderChangedPublisher.PublishAsync(entry.StoreId, entry.OrderId, status.ToString(), cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Order-changed hub publish failed for order {OrderId}", entry.OrderId);
            }
        }
    }

    private bool RecordProviderPayment(EcommerceOrder order, string? paymentId, PaymentStatus status, string? providerStatus, DateTime now)
    {
        var rows = order.PaymentTransactions.OrderBy(t => t.CreatedAt).ToList();

        if (paymentId is null)
        {
            rows[0].UpdatePaymentStatus(status, null, now);
            return false;
        }

        var existing = rows.FirstOrDefault(t => IsSamePayment(t, paymentId));
        if (existing is not null)
        {
            existing.RecordProviderPayment(paymentId, status, providerStatus, now);
            return false;
        }

        var unbound = rows.FirstOrDefault(t => t.ProviderPaymentId is null && !IsNumericPaymentId(t.ProviderReference));
        if (unbound is not null)
        {
            unbound.RecordProviderPayment(paymentId, status, providerStatus, now);
            return true;
        }

        var provider = rows[0].Provider;
        var row = new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, provider, order.Total, status, now);
        row.RecordProviderPayment(paymentId, status, providerStatus, now);
        _orderRepository.AddPaymentTransaction(row);
        order.PaymentTransactions.Add(row);
        return true;
    }

    private static bool IsSamePayment(PaymentTransaction transaction, string paymentId) =>
        transaction.ProviderPaymentId == paymentId
        || (transaction.ProviderPaymentId is null && transaction.ProviderReference == paymentId && IsNumericPaymentId(paymentId));

    private static bool HasProviderPaymentId(PaymentTransaction transaction) =>
        transaction.ProviderPaymentId is not null || IsNumericPaymentId(transaction.ProviderReference);

    private static bool IsNumericPaymentId(string? value) =>
        !string.IsNullOrEmpty(value) && value.All(char.IsAsciiDigit);

    private void RaiseAttention(EcommerceOrder order, OrderAttentionReason reason, string? paymentId, DateTime now, List<AttentionAuditEntry> audit)
    {
        var previous = order.AttentionResolvedAt is null ? order.AttentionReason : OrderAttentionReason.None;
        if (order.RaiseAttention(reason, now))
        {
            _orderRepository.AddAttentionHistory(OrderAttentionHistory.Raised(order, reason, paymentId, now));
        }

        audit.Add(new AttentionAuditEntry(order.Id, order.StoreId, reason, previous, order.AttentionReason, paymentId, now));
    }

    private void WriteAttentionAudit(IReadOnlyList<AttentionAuditEntry> audit)
    {
        foreach (var entry in audit)
        {
            _logger.LogWarning(
                "AUDIT order-attention-raised: order {OrderId} store {StoreId} raised {RaisedReason} for MercadoPago payment {ProviderPaymentId} at {RaisedAt:o}; previous {PreviousReason}, stored {StoredReason}.",
                entry.OrderId,
                entry.StoreId,
                entry.Raised,
                entry.ProviderPaymentId,
                entry.At,
                entry.Previous,
                entry.Stored);
        }
    }

    private async Task RestoreOrderStockOnceAsync(EcommerceOrder order, Guid storeId, Guid? userId, DateTime now, string notes, CancellationToken ct)
    {
        if (!await _orderRepository.TryClaimStockRestoreAsync(order.Id, now, ct))
        {
            return;
        }

        var lines = order.Items
            .GroupBy(i => i.ProductId)
            .Select(g => (
                ProductId: g.Key,
                Quantity: g.Sum(i => i.RemainingRestorable)))
            .Where(l => l.Quantity > 0m)
            .OrderBy(l => l.ProductId)
            .ToList();

        foreach (var item in order.Items)
        {
            item.MarkFullyRestored();
        }

        foreach (var (productId, quantity) in lines)
        {
            if (!await _storeInventoryRepository.TryRestoreStockAtomicallyAsync(storeId, productId, quantity, ct))
            {
                continue;
            }

            await _stockMovementRepository.AddAsync(new StockMovement
            {
                Id = Guid.NewGuid(),
                ProductId = productId,
                StoreId = storeId,
                Quantity = quantity,
                Type = MovementType.Inbound,
                CreatedAt = now,
                UserId = userId,
                Notes = notes,
                EcommerceOrderId = order.Id,
                Reason = StockMovementReason.OrderStockRestore
            }, ct);
        }
    }

    private async Task<bool> ApplyPartialRefundStockRestoresAsync(
        EcommerceOrder order,
        Guid storeId,
        Guid resolvedBy,
        OrderAttentionReason resolvedReason,
        IReadOnlyList<PartialRefundStockRestoreLine>? stockRestores,
        DateTime now,
        CancellationToken ct)
    {
        var picks = (stockRestores ?? [])
            .Where(p => p is not null)
            .Select(p => (p.OrderItemId, Quantity: p.Quantity))
            .ToList();

        if (picks.Count == 0)
        {
            return false;
        }

        if (resolvedReason != OrderAttentionReason.PartialRefund)
        {
            throw new DomainValidationException(
                "Solo podés reponer stock al resolver una alerta de reembolso parcial.");
        }

        if (order.StockRestoredAt is not null)
        {
            throw new DomainValidationException(
                "El stock de este pedido ya se repuso por completo.");
        }

        if (picks.Select(p => p.OrderItemId).Distinct().Count() != picks.Count)
        {
            throw new DomainValidationException(
                "Cada artículo del pedido puede aparecer una sola vez.");
        }

        var linesById = order.Items.ToDictionary(i => i.Id);
        var restored = new List<(Guid OrderItemId, Guid ProductId, string ProductName, decimal Quantity)>();

        foreach (var pick in picks.OrderBy(p => p.OrderItemId))
        {
            if (pick.Quantity <= 0m)
            {
                throw new DomainValidationException(
                    "La cantidad a reponer tiene que ser mayor que cero.");
            }

            if (!linesById.TryGetValue(pick.OrderItemId, out var item))
            {
                throw new DomainValidationException(
                    "Uno de los artículos no pertenece a este pedido.");
            }

            if (pick.Quantity > item.RemainingRestorable)
            {
                throw new DomainValidationException(
                    $"No podés reponer más de lo vendido para «{item.ProductName}».");
            }

            restored.Add((item.Id, item.ProductId, item.ProductName, pick.Quantity));
        }

        var stockMutated = false;
        var applied = new List<(Guid OrderItemId, Guid ProductId, string ProductName, decimal Quantity)>();
        foreach (var entry in restored.OrderBy(r => r.ProductId).ThenBy(r => r.OrderItemId))
        {
            if (!await _storeInventoryRepository.TryRestoreStockAtomicallyAsync(
                    storeId, entry.ProductId, entry.Quantity, ct))
            {
                _logger.LogWarning(
                    "Partial stock restore rejected for order {OrderId} line {OrderItemId} product {ProductId}: no inventory row in store {StoreId}",
                    order.Id, entry.OrderItemId, entry.ProductId, storeId);
                throw new DomainValidationException(
                    $"No hay inventario de «{entry.ProductName}» en esta tienda, así que no se puede reponer.");
            }

            if (!linesById[entry.OrderItemId].TryRecordRestoredQuantity(entry.Quantity))
            {
                throw new DomainValidationException(
                    $"No podés reponer más de lo vendido para «{entry.ProductName}».");
            }

            stockMutated = true;
            applied.Add(entry);

            await _stockMovementRepository.AddAsync(new StockMovement
            {
                Id = Guid.NewGuid(),
                ProductId = entry.ProductId,
                StoreId = storeId,
                Quantity = entry.Quantity,
                Type = MovementType.Inbound,
                CreatedAt = now,
                UserId = resolvedBy,
                Notes = $"Order {order.Id} partial refund restore (line {entry.OrderItemId})",
                EcommerceOrderId = order.Id,
                Reason = StockMovementReason.OrderPartialStockRestore
            }, ct);
        }

        _logger.LogWarning(
            "AUDIT order-partial-stock-restore: order {OrderId} store {StoreId} restored {LineCount} line(s) totaling {TotalQty} by user {ResolvedBy}: {Lines}",
            order.Id,
            storeId,
            applied.Count,
            applied.Sum(r => r.Quantity),
            resolvedBy,
            string.Join(", ", applied.Select(r => $"{r.OrderItemId}={r.Quantity}")));

        return stockMutated;
    }

    private static PaymentAfterCancellationException PaidAfterCancellation(Guid orderId, string? providerReference) =>
        new(orderId, providerReference);

    private sealed class ConcurrentPaidTransitionException : Exception
    {
    }

    private async Task<EcommerceOrderDto> ResolveConcurrentPaidTransitionAsync(Guid orderId, Exception ex, CancellationToken cancellationToken)
    {
        _unitOfWork.ClearChangeTracker();
        var current = await _orderRepository.GetWithItemsAsync(orderId, cancellationToken);
        if (current is { Status: EcommerceOrderStatus.Paid or EcommerceOrderStatus.Fulfilled })
        {
            return MapOrder(current);
        }

        throw new OrderConcurrencyException(
            "El pedido fue modificado por otra operación. Reintentá.", ex);
    }

    public async Task<int> ExpireStaleReservationsAsync(TimeSpan cardTtl, TimeSpan cashTtl, int batchSize = 100, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var expired = await _orderRepository.GetExpiredStockReservationsAsync(now - cardTtl, now - cashTtl, batchSize, cancellationToken);
        var cancelled = 0;

        foreach (var (orderId, storeId) in expired)
        {
            try
            {
                _unitOfWork.ClearChangeTracker();
                using (_tenantContext.RunAs(storeId, "order-reservation-expiry-order"))
                {
                    await UpdateOrderStatusAsync(orderId, nameof(EcommerceOrderStatus.Cancelled), null, storeId, cancellationToken);
                }

                cancelled++;
            }
            catch (Exception ex) when (ex is InvalidStatusException or DomainValidationException or OrderNotFoundException or OrderConcurrencyException or DbUpdateException)
            {
            }
        }

        return cancelled;
    }

    private async Task<bool> DeductUnlessReservedAsync(EcommerceOrder order, Guid storeId, CancellationToken ct)
    {
        if (await _orderRepository.TryConsumeStockReservationAsync(order.Id, ct))
        {
            return true;
        }

        foreach (var item in order.Items.OrderBy(i => i.ProductId))
        {
            var deducted = await _storeInventoryRepository.TryDeductStockAtomicallyAsync(storeId, item.ProductId, item.Quantity, ct);
            if (!deducted)
            {
                throw new InsufficientStockException($"Insufficient stock for product {item.ProductName}.");
            }
        }

        return false;
    }

    private async Task<bool> ReleaseReservationAsync(EcommerceOrder order, Guid? userId, DateTime now, string reason, CancellationToken ct)
    {
        if (!await _orderRepository.TryConsumeStockReservationAsync(order.Id, ct))
        {
            return false;
        }

        foreach (var item in order.Items.OrderBy(i => i.ProductId))
        {
            await _storeInventoryRepository.TryRestoreStockAtomicallyAsync(order.StoreId, item.ProductId, item.Quantity, ct);
            await _stockMovementRepository.AddAsync(new StockMovement
            {
                Id = Guid.NewGuid(),
                ProductId = item.ProductId,
                StoreId = order.StoreId,
                Quantity = item.Quantity,
                Type = MovementType.Inbound,
                CreatedAt = now,
                UserId = userId,
                Notes = $"Order {order.OrderToken} reservation released ({reason})"
            }, ct);
        }

        return true;
    }

    private static EcommerceOrderDto MapStaffOrder(EcommerceOrder order)
    {
        return MapOrder(order) with
        {
            AttentionReason = order.AttentionReason.ToString(),
            NeedsAttention = order.NeedsAttention,
            AttentionRaisedAt = order.AttentionRaisedAt,
            AttentionResolvedAt = order.AttentionResolvedAt,
            StockRestoredAt = order.StockRestoredAt,
            Payments = (order.PaymentTransactions ?? [])
                .OrderBy(t => t.CreatedAt)
                .Select(t => new OrderPaymentDto
                {
                    PaymentId = t.ProviderPaymentId ?? (IsNumericPaymentId(t.ProviderReference) ? t.ProviderReference : null),
                    Amount = t.Amount,
                    Status = t.Status.ToString(),
                    ProviderStatus = t.ProviderStatus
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
                    Id = i.Id,
                    ProductId = i.ProductId,
                    ProductName = i.ProductName,
                    Barcode = i.Barcode,
                    UnitPrice = i.UnitPrice,
                    Quantity = i.Quantity,
                    QuantityRestored = i.QuantityRestored,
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
