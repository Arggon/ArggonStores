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
    private readonly ITaxPolicy? _taxPolicy;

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
        ITaxPolicy? taxPolicy = null)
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
        _taxPolicy = taxPolicy;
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

        // Tax kill-switch (bug-taxes-flag-stale-cart-order): CartService zeroes the
        // tax only when a cart is (re)written. A cart saved while taxes were on and
        // checked out after Features:Taxes:Enabled was turned off still carries its
        // old IVA, and copying it verbatim would charge it. With taxes off the order
        // is stamped tax-free here, whatever the cart snapshot says.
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
            taxesOff ? 0m : item.TaxRate,
            item.LineSubTotal,
            taxesOff ? 0m : item.LineTaxTotal,
            taxesOff ? item.LineSubTotal : item.LineTotal)).ToList();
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
                    orderTotal,
                    PaymentStatus.Pending,
                    now)
            ];
        }

        // Stock reservation (task-storefront-stock-reservation): the order's quantities
        // are deducted atomically when it is placed — the same guarded
        // UPDATE ... WHERE Stock >= qty the POS uses — so the last unit can never be
        // sold twice, whether the competitor is another online order or a POS sale.
        // The reservation is consumed by the Paid transition (no second deduction) or
        // released on cancellation, payment failure or expiry. Rows are locked in
        // ProductId order (same as the POS) to avoid deadlocks. Any failure rolls the
        // whole transaction back, including deductions already applied.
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

        // A reserved order already holds its stock, so the free-stock pre-check would
        // wrongly reject it (e.g. it reserved the last unit). Legacy orders keep it.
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
                            // Security P2-a (#746): the execution strategy can re-run this
                            // delegate, so start every attempt from a clean tracker.
                            _unitOfWork.ClearChangeTracker();

                            // Security P2-1/P2-b (#746): lock the order row first and require
                            // the committed status to still be the one we validated against.
                            await EnsureStatusUnchangedUnderLockAsync(id, oldStatus, ct);

                            order = await _orderRepository.GetWithItemsAsync(id, ct)
                                ?? throw new OrderConcurrencyException("El pedido fue modificado por otra operación. Reintentá.");

                            order.TransitionTo(newStatus);
                            order.SetProcessedBy(processedByUserId);

                            var reservationConsumed = await DeductUnlessReservedAsync(order, deductionStoreId, ct);

                            // #757 audit trail: the reservation row is now the order's only
                            // outbound movement, so record who marked it paid on it.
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
                        // The transaction rolled back: the next attempt clears the
                        // tracker and reloads the order under the row lock, and
                        // re-reads the receipt count.
                        _unitOfWork.ClearChangeTracker();
                    }
                }
            }
            catch (Exception ex) when (IsConcurrentOrderWrite(ex))
            {
                // A concurrent writer (second replica, second approved payment for
                // the same order, or the manual status endpoint) already moved the
                // order: our deduction and sale rolled back with the transaction.
                return await ResolveConcurrentPaidTransitionAsync(order.Id, ex, cancellationToken);
            }
            catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex))
            {
                // Retry budget exhausted: the receipt number stayed contested
                // for every attempt. Typed conflict, mapped to HTTP 409 —
                // never a 500.
                throw new ReceiptNumberConflictException(
                    "No se pudo asignar un número de recibo único después de varios intentos. Reintentá la operación.", ex);
            }
        }
        else
        {
            // QA round-3 blocker (#746): cancel, expiry and every other transition take
            // the same row lock as the paid path and require the committed status to
            // still be the one validated above, so a concurrent Mark-as-Paid and cancel
            // serialize: exactly one wins, the loser gets a 409.
            stockMutated = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                _unitOfWork.ClearChangeTracker();

                var committed = await _orderRepository.LockStatusForUpdateAsync(id, ct);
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

                    foreach (var item in order.Items)
                    {
                        var inventory = await _storeInventoryRepository.GetByStoreAndProductAsync(orderStoreId, item.ProductId, ct);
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
                            }, ct);
                        }
                    }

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
        var expectedStatus = order.Status;
        var stockMutated = false;

        if (mappedPaymentStatus == PaymentStatus.Paid && expectedStatus == EcommerceOrderStatus.Cancelled)
        {
            // Paid after cancel/expiry, seen at load time: no lock race involved.
            await FlagPaidAfterCancellationAsync(orderId, providerReference, now, cancellationToken);
        }

        if (mappedPaymentStatus == PaymentStatus.Paid && !wasPaid)
        {
            stockMutated = true;

            var deductionStoreId = order.StoreId;
            var paidAfterCancellation = false;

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
                        paidAfterCancellation = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
                        {
                            // Security P2-a (#746): the execution strategy can re-run this
                            // delegate, so start every attempt from a clean tracker.
                            _unitOfWork.ClearChangeTracker();

                            // Security P2-1/P2-b (#746): lock the order row first and require
                            // the committed status to still be the one we loaded.
                            var committed = await _orderRepository.LockStatusForUpdateAsync(orderId, ct);
                            if (committed == EcommerceOrderStatus.Cancelled)
                            {
                                // A cancel/expiry won the race: keep it Cancelled, no sale,
                                // no stock change; record the money as needing a refund.
                                await MarkPaymentTransactionPaidAsync(orderId, providerReference, now, ct);
                                return true;
                            }

                            ThrowIfStatusChanged(committed, expectedStatus);

                            order = await ReloadWithItemsAndTransactionsAsync(orderId, ct);
                            paymentTransaction = order.PaymentTransactions.SingleOrDefault()
                                ?? throw new DomainValidationException("Payment transaction not found.");

                            order.ApplyPaymentStatus(mappedPaymentStatus, now);

                            paymentTransaction.UpdatePaymentStatus(mappedPaymentStatus, providerReference, now);

                            var reservationConsumed = await DeductUnlessReservedAsync(order, deductionStoreId, ct);

                            await _saleService.CreateSaleFromOrderAsync(order, null, reservationConsumed, ct);

                            return false;
                        }, cancellationToken);

                        break;
                    }
                    catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex) && !IsDuplicateOrderSale(ex) && attempt < MaxReceiptNumberingAttempts)
                    {
                        // The transaction rolled back: the next attempt clears the
                        // tracker and reloads the order graph under the row lock.
                        _unitOfWork.ClearChangeTracker();
                    }
                }

                if (paidAfterCancellation)
                {
                    throw PaidAfterCancellation(orderId, providerReference);
                }
            }
            catch (Exception ex) when (IsConcurrentOrderWrite(ex))
            {
                // A concurrent writer (second replica, second approved payment for
                // the same order, or the manual status endpoint) already moved the
                // order: our deduction and sale rolled back with the transaction.
                return await ResolveConcurrentPaidTransitionAsync(order.Id, ex, cancellationToken);
            }
            catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex))
            {
                // Retry budget exhausted: typed conflict, mapped to HTTP 409 at
                // HTTP entry points — never a 500.
                throw new ReceiptNumberConflictException(
                    "No se pudo asignar un número de recibo único después de varios intentos. Reintentá la operación.", ex);
            }
        }
        else
        {
            // QA round-3 blocker (#746): non-paid payment updates serialize on the same
            // row lock and status re-check as every other order transition.
            stockMutated = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                _unitOfWork.ClearChangeTracker();

                var committed = await _orderRepository.LockStatusForUpdateAsync(orderId, ct);
                ThrowIfStatusMoved(committed, expectedStatus);

                order = await ReloadWithItemsAndTransactionsAsync(orderId, ct);
                paymentTransaction = order.PaymentTransactions.SingleOrDefault()
                    ?? throw new DomainValidationException("Payment transaction not found.");

                order.ApplyPaymentStatus(mappedPaymentStatus, now);

                paymentTransaction.UpdatePaymentStatus(mappedPaymentStatus, providerReference, now);

                // Rejected payment: give the reserved stock back in the same
                // transaction as the status change. A later approval (MercadoPago
                // retry) finds no reservation and deducts atomically again.
                var released = mappedPaymentStatus == PaymentStatus.Failed && order.StockReserved
                    && await ReleaseReservationAsync(order, null, now, "payment failed", ct);

                await _unitOfWork.SaveChangesAsync(ct);
                return released;
            }, cancellationToken);
        }

        if (stockMutated)
        {
            await _stockVersionService.BumpAsync(order.StoreId, cancellationToken);
        }

        await _orderChangedPublisher.PublishAsync(order.StoreId, order.Id, order.Status.ToString(), cancellationToken);

        return MapOrder(order);
    }

    private bool IsDuplicateOrderSale(DbUpdateException ex) =>
        _dbExceptionInspector.IsUniqueViolationOn(ex, Sale.OrderIdUniqueIndexName)
        || _dbExceptionInspector.IsUniqueViolationOn(ex, Sale.ExternalIdUniqueIndexName);

    private bool IsConcurrentOrderWrite(Exception ex) =>
        ex is ConcurrentPaidTransitionException or DbUpdateConcurrencyException
        || (ex is DbUpdateException dbEx && IsDuplicateOrderSale(dbEx));

    private async Task EnsureStatusUnchangedUnderLockAsync(Guid orderId, EcommerceOrderStatus expected, CancellationToken ct)
    {
        var committed = await _orderRepository.LockStatusForUpdateAsync(orderId, ct);
        ThrowIfStatusChanged(committed, expected);
    }

    /// <summary>
    /// Reviewer blocker / Security P2-b (#746): the paid transition is only valid from the
    /// status validated before the transaction. Already Paid/Fulfilled resolves as an
    /// idempotent no-op; any other change (cancel, expiry) or a missing row is a 409.
    /// </summary>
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

    /// <summary>
    /// Non-paid transitions (#746 round 4): the committed status must still equal the one
    /// validated before the transaction; any change or a missing row is a 409.
    /// </summary>
    private static void ThrowIfStatusMoved(EcommerceOrderStatus? committed, EcommerceOrderStatus expected)
    {
        if (committed is null || committed.Value != expected)
        {
            throw new OrderConcurrencyException("El pedido fue modificado por otra operación. Reintentá.");
        }
    }

    private async Task<EcommerceOrder> ReloadWithItemsAndTransactionsAsync(Guid orderId, CancellationToken ct)
    {
        var order = await _orderRepository.GetWithTransactionsAsync(orderId, ct)
            ?? throw new OrderConcurrencyException("El pedido fue modificado por otra operación. Reintentá.");
        var withItems = await _orderRepository.GetWithItemsAsync(orderId, ct);
        if (withItems is not null)
        {
            order.Items = withItems.Items;
        }

        return order;
    }

    private async Task MarkPaymentTransactionPaidAsync(Guid orderId, string? providerReference, DateTime now, CancellationToken ct)
    {
        var cancelled = await _orderRepository.GetWithTransactionsAsync(orderId, ct);
        var transaction = cancelled?.PaymentTransactions.SingleOrDefault();
        if (transaction is not null)
        {
            // The order stays Cancelled; a Paid transaction on a Cancelled order is the
            // refund-required marker (no sale, no stock movement).
            transaction.UpdatePaymentStatus(PaymentStatus.Paid, providerReference, now);
            await _unitOfWork.SaveChangesAsync(ct);
        }
    }

    private async Task FlagPaidAfterCancellationAsync(Guid orderId, string? providerReference, DateTime now, CancellationToken cancellationToken)
    {
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            _unitOfWork.ClearChangeTracker();
            var committed = await _orderRepository.LockStatusForUpdateAsync(orderId, ct);

            // Reviewer low (#746): the order left Cancelled before we locked it; never
            // flag a refund on a stale read, surface the conflict (409) instead.
            ThrowIfStatusMoved(committed, EcommerceOrderStatus.Cancelled);

            await MarkPaymentTransactionPaidAsync(orderId, providerReference, now, ct);
            return true;
        }, cancellationToken);

        throw PaidAfterCancellation(orderId, providerReference);
    }

    // Logged by the caller (WebhookEventProcessor), which marks the event for refund.
    private static PaymentAfterCancellationException PaidAfterCancellation(Guid orderId, string? providerReference) =>
        new(orderId, providerReference);

    /// <summary>Raised inside the paid transaction when another writer already paid the order.</summary>
    private sealed class ConcurrentPaidTransitionException : Exception
    {
    }

    /// <summary>
    /// Paid transition lost a race (Security P2-1, #746). If the winner left the order
    /// Paid (or already Fulfilled) the request is an idempotent no-op: exactly one sale
    /// and one stock deduction exist. Anything else is a retryable conflict.
    /// </summary>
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

        foreach (var orderId in expired)
        {
            try
            {
                _unitOfWork.ClearChangeTracker();
                await UpdateOrderStatusAsync(orderId, nameof(EcommerceOrderStatus.Cancelled), null, null, cancellationToken);
                cancelled++;
            }
            catch (Exception ex) when (ex is InvalidStatusException or DomainValidationException or OrderNotFoundException or OrderConcurrencyException or DbUpdateException)
            {
                // The order moved on concurrently (paid, failed, cancelled; under the
                // row lock that is an OrderConcurrencyException and the sweep skips it): its
                // reservation was consumed by that path, nothing to expire.
            }
        }

        return cancelled;
    }

    /// <summary>
    /// Paid transition: a reserved order already holds its stock, so consuming the
    /// reservation replaces the deduction. Legacy (or released) orders deduct atomically.
    /// The consume is a guarded UPDATE, so a concurrent release cannot also restore it.
    /// Returns true when a reservation was consumed (its outbound movement already exists).
    /// </summary>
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

    /// <summary>
    /// Returns the reserved quantities to StoreInventories. Only the caller that wins the
    /// guarded consume restores stock, so cancel/expiry/payment-failure races are safe.
    /// </summary>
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
