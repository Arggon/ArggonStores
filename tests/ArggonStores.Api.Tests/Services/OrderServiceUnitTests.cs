using Microsoft.Extensions.Logging.Abstractions;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Application.Common;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Sales;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Products;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace ArggonStores.Tests.Services;

public class OrderServiceUnitTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid OtherStoreId = Guid.NewGuid();
    private static readonly Guid CartId = Guid.NewGuid();
    private static readonly Guid ProductId = Guid.NewGuid();

    private static OrderService CreateService(
        out Mock<IOrderRepository> orderRepository,
        out Mock<ISaleRepository> saleRepository,
        out Mock<IStoreInventoryRepository> inventoryRepository,
        out Mock<IStockMovementRepository> stockMovementRepository,
        out Mock<IUnitOfWork> unitOfWork,
        out Mock<ICartRepository> cartRepository,
        out Mock<ISaleService> saleService,
        out Mock<IStockVersionService> stockVersionService)
    {
        return CreateServiceWithPublisher(
            out orderRepository,
            out saleRepository,
            out inventoryRepository,
            out stockMovementRepository,
            out unitOfWork,
            out cartRepository,
            out saleService,
            out stockVersionService).Service;
    }

    private static (OrderService Service, Mock<IOrderChangedPublisher> Publisher) CreateServiceWithPublisher(
        out Mock<IOrderRepository> orderRepository,
        out Mock<ISaleRepository> saleRepository,
        out Mock<IStoreInventoryRepository> inventoryRepository,
        out Mock<IStockMovementRepository> stockMovementRepository,
        out Mock<IUnitOfWork> unitOfWork,
        out Mock<ICartRepository> cartRepository,
        out Mock<ISaleService> saleService,
        out Mock<IStockVersionService> stockVersionService,
        ITaxPolicy? taxPolicy = null)
    {
        orderRepository = new Mock<IOrderRepository>();
        saleRepository = new Mock<ISaleRepository>();
        inventoryRepository = new Mock<IStoreInventoryRepository>();
        stockMovementRepository = new Mock<IStockMovementRepository>();
        unitOfWork = new Mock<IUnitOfWork>();
        cartRepository = new Mock<ICartRepository>();
        saleService = new Mock<ISaleService>();
        stockVersionService = new Mock<IStockVersionService>();
        var orderChangedPublisher = new Mock<IOrderChangedPublisher>();

        // Defaults for the stock-reservation flow (task-storefront-stock-reservation):
        // transactions run their body, and placing an order can reserve stock.
        // Individual tests override these setups (Moq: last setup wins).
        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((operation, ct) => operation(ct));
        inventoryRepository
            .Setup(r => r.TryDeductStockAtomicallyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        // The paid transition re-checks the committed status under the row lock (#746).
        orderRepository
            .Setup(r => r.LockStatusForUpdateAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EcommerceOrderStatus.PendingPayment);

        var service = new OrderService(
            orderRepository.Object,
            saleRepository.Object,
            inventoryRepository.Object,
            stockMovementRepository.Object,
            unitOfWork.Object,
            cartRepository.Object,
            saleService.Object,
            stockVersionService.Object,
            orderChangedPublisher.Object,
            new Mock<IDbExceptionInspector>().Object,
            new TenantContext(NullLogger<TenantContext>.Instance),
            taxPolicy);

        return (service, orderChangedPublisher);
    }

    private static EcommerceCart BuildCart(EcommerceOrderItem item, Guid? storeId = null)
    {
        var cart = new EcommerceCart(CartId, storeId ?? StoreId, DateTime.UtcNow, "jane@example.com", 100m, 10m, 110m);
        cart.Items =
        [
            new EcommerceCartItem(Guid.NewGuid(), item.ProductId, item.ProductName, item.Barcode, item.UnitPrice, item.Quantity, item.TaxRate, item.LineSubTotal, item.LineTaxTotal, item.LineTotal)
        ];
        return cart;
    }

    private static EcommerceOrderItem BuildOrderItem(decimal quantity = 2m)
    {
        return new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Milk", "1234567890", 10m, quantity, 0.21m, 10m * quantity, 2.10m * quantity, 12.10m * quantity);
    }

    private static EcommerceOrder BuildOrder(EcommerceOrderStatus status, PaymentStatus paymentStatus, Guid? storeId = null)
    {
        var order = new EcommerceOrder(
            Guid.NewGuid(),
            storeId ?? StoreId,
            CartId,
            "order-token",
            "Jane Doe",
            "jane@example.com",
            null,
            FulfillmentMethod.Pickup,
            null,
            null,
            null,
            null,
            null,
            null,
            100m,
            10m,
            110m,
            DateTime.UtcNow,
            status,
            paymentStatus,
            paymentStatus == PaymentStatus.Paid ? DateTime.UtcNow : null);
        order.Items = [BuildOrderItem()];
        return order;
    }

    private static void SetupOrder(Mock<IOrderRepository> orderRepository, EcommerceOrder order)
    {
        orderRepository
            .Setup(r => r.GetWithItemsAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        orderRepository
            .Setup(r => r.GetWithItemsAndTransactionsAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        // Every transition re-checks the committed status under the row lock (#746
        // round 4); the mocked row holds the order's current status.
        orderRepository
            .Setup(r => r.LockStatusForUpdateAsync(order.Id, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => order.Status);
    }

    // ── OrderChanged publishing ──────────────────────────────────────

    [Fact]
    public async Task CreateOrder_Success_PublishesOrderChangedWithPendingPayment()
    {
        var (service, orderChangedPublisher) = CreateServiceWithPublisher(out _, out _, out var inventoryRepository, out _, out _, out var cartRepository, out _, out _);

        var cart = BuildCart(BuildOrderItem());
        cartRepository
            .Setup(r => r.GetWithItemsAsync(CartId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cart);

        inventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 50m, 0, DateTime.UtcNow)]);

        var request = new CreateOrderRequest
        {
            CartId = CartId,
            CustomerName = "Jane Doe",
            CustomerEmail = "jane@example.com",
            FulfillmentMethod = "Pickup"
        };

        var result = await service.CreateOrderAsync(request, StoreId);

        Assert.Equal("PendingPayment", result.Status);
        orderChangedPublisher.Verify(p => p.PublishAsync(StoreId, result.Id, "PendingPayment", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateOrderStatus_ToPaid_PublishesOrderChanged()
    {
        var (service, orderChangedPublisher) = CreateServiceWithPublisher(out var orderRepository, out _, out var inventoryRepository, out _, out var unitOfWork, out _, out _, out _);

        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        SetupOrder(orderRepository, order);

        inventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 10m, 0, DateTime.UtcNow)]);

        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((operation, ct) => operation(ct));

        inventoryRepository
            .Setup(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await service.UpdateOrderStatusAsync(order.Id, "Paid", null, StoreId);

        Assert.Equal("Paid", result.Status);
        orderChangedPublisher.Verify(p => p.PublishAsync(StoreId, order.Id, "Paid", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateOrderStatus_PaidToFulfilled_PublishesOrderChanged()
    {
        var (service, orderChangedPublisher) = CreateServiceWithPublisher(out var orderRepository, out _, out _, out _, out _, out _, out _, out _);

        var order = BuildOrder(EcommerceOrderStatus.Paid, PaymentStatus.Paid);
        SetupOrder(orderRepository, order);

        var result = await service.UpdateOrderStatusAsync(order.Id, "Fulfilled", null, StoreId);

        Assert.Equal("Fulfilled", result.Status);
        orderChangedPublisher.Verify(p => p.PublishAsync(StoreId, order.Id, "Fulfilled", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdatePaymentStatus_ApprovedToPaid_PublishesOrderChanged()
    {
        var (service, orderChangedPublisher) = CreateServiceWithPublisher(out var orderRepository, out _, out var inventoryRepository, out _, out var unitOfWork, out _, out _, out _);

        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        order.PaymentTransactions =
        [
            new PaymentTransaction(Guid.NewGuid(), StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow)
        ];
        SetupOrder(orderRepository, order);
        orderRepository
            .Setup(r => r.GetWithTransactionsAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);

        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((operation, ct) => operation(ct));

        inventoryRepository
            .Setup(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await service.UpdatePaymentStatusAsync(order.Id, "approved");

        Assert.Equal("Paid", result.Status);
        Assert.Equal("Paid", result.PaymentStatus);
        orderChangedPublisher.Verify(p => p.PublishAsync(StoreId, order.Id, "Paid", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateOrderStatus_InvalidTransition_DoesNotPublishOrderChanged()
    {
        var (service, orderChangedPublisher) = CreateServiceWithPublisher(out var orderRepository, out _, out _, out _, out _, out _, out _, out _);

        var order = BuildOrder(EcommerceOrderStatus.Draft, PaymentStatus.Pending);
        SetupOrder(orderRepository, order);

        await Assert.ThrowsAsync<InvalidStatusException>(() =>
            service.UpdateOrderStatusAsync(order.Id, "Fulfilled", null, StoreId));

        orderChangedPublisher.Verify(p => p.PublishAsync(It.IsAny<Guid?>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateOrderStatus_AtomicDeductFails_DoesNotPublishOrderChanged()
    {
        var (service, orderChangedPublisher) = CreateServiceWithPublisher(out var orderRepository, out _, out var inventoryRepository, out _, out var unitOfWork, out _, out _, out _);

        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        SetupOrder(orderRepository, order);

        inventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 10m, 0, DateTime.UtcNow)]);

        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((operation, ct) => operation(ct));

        inventoryRepository
            .Setup(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        await Assert.ThrowsAsync<InsufficientStockException>(() =>
            service.UpdateOrderStatusAsync(order.Id, "Paid", null, StoreId));

        orderChangedPublisher.Verify(p => p.PublishAsync(It.IsAny<Guid?>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── CreateOrderAsync ─────────────────────────────────────────────

    [Fact]
    public async Task CreateOrder_MissingCustomerName_Throws()
    {
        var service = CreateService(out _, out _, out _, out _, out _, out _, out _, out _);

        var request = new CreateOrderRequest
        {
            CartId = CartId,
            CustomerEmail = "jane@example.com",
            FulfillmentMethod = "Pickup"
        };

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateOrderAsync(request, StoreId));
        Assert.Equal("Customer name is required.", ex.Message);
    }

    [Fact]
    public async Task CreateOrder_MissingCustomerEmail_Throws()
    {
        var service = CreateService(out _, out _, out _, out _, out _, out _, out _, out _);

        var request = new CreateOrderRequest
        {
            CartId = CartId,
            CustomerName = "Jane Doe",
            FulfillmentMethod = "Pickup"
        };

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateOrderAsync(request, StoreId));
        Assert.Equal("Customer email is required.", ex.Message);
    }

    [Fact]
    public async Task CreateOrder_CartNotFound_Throws()
    {
        var service = CreateService(out _, out _, out _, out _, out _, out var cartRepository, out _, out _);

        cartRepository
            .Setup(r => r.GetWithItemsAsync(CartId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((EcommerceCart?)null);

        var request = new CreateOrderRequest
        {
            CartId = CartId,
            CustomerName = "Jane Doe",
            CustomerEmail = "jane@example.com",
            FulfillmentMethod = "Pickup"
        };

        await Assert.ThrowsAsync<CartNotFoundException>(() => service.CreateOrderAsync(request, StoreId));
    }

    [Fact]
    public async Task CreateOrder_CartFromAnotherStore_Throws()
    {
        var service = CreateService(out _, out _, out _, out _, out _, out var cartRepository, out _, out _);

        var cart = BuildCart(BuildOrderItem(), OtherStoreId);
        cartRepository
            .Setup(r => r.GetWithItemsAsync(CartId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cart);

        var request = new CreateOrderRequest
        {
            CartId = CartId,
            CustomerName = "Jane Doe",
            CustomerEmail = "jane@example.com",
            FulfillmentMethod = "Pickup"
        };

        await Assert.ThrowsAsync<CartNotFoundException>(() => service.CreateOrderAsync(request, StoreId));
    }

    [Fact]
    public async Task CreateOrder_InsufficientStock_Throws()
    {
        var service = CreateService(out _, out _, out var inventoryRepository, out _, out _, out var cartRepository, out _, out _);

        var cart = BuildCart(BuildOrderItem(quantity: 5m));
        cartRepository
            .Setup(r => r.GetWithItemsAsync(CartId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cart);

        inventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 2m, 0, DateTime.UtcNow)]);

        var request = new CreateOrderRequest
        {
            CartId = CartId,
            CustomerName = "Jane Doe",
            CustomerEmail = "jane@example.com",
            FulfillmentMethod = "Pickup"
        };

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateOrderAsync(request, StoreId));
        Assert.Equal("Product Milk is no longer available in the requested quantity.", ex.Message);
    }

    [Fact]
    public async Task CreateOrder_Valid_ConvertsCartToOrderWithPendingPayment()
    {
        var service = CreateService(out var orderRepository, out _, out var inventoryRepository, out _, out var unitOfWork, out var cartRepository, out _, out _);

        var cart = BuildCart(BuildOrderItem());
        cartRepository
            .Setup(r => r.GetWithItemsAsync(CartId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cart);

        inventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 50m, 0, DateTime.UtcNow)]);

        var request = new CreateOrderRequest
        {
            CartId = CartId,
            CustomerName = "Jane Doe",
            CustomerEmail = "jane@example.com",
            CustomerPhone = "555-1234",
            FulfillmentMethod = "Delivery"
        };

        var result = await service.CreateOrderAsync(request, StoreId);

        Assert.Equal(CartId, result.SourceCartId);
        Assert.Equal("Jane Doe", result.CustomerName);
        Assert.Equal("jane@example.com", result.CustomerEmail);
        Assert.Equal("Delivery", result.FulfillmentMethod);
        Assert.Equal("PendingPayment", result.Status);
        Assert.Equal("Pending", result.PaymentStatus);
        Assert.Equal(100m, result.SubTotal);
        Assert.Equal(10m, result.TaxTotal);
        Assert.Equal(110m, result.Total);
        Assert.False(string.IsNullOrWhiteSpace(result.OrderToken));
        var item = Assert.Single(result.Items);
        Assert.Equal("Milk", item.ProductName);
        Assert.Equal(2m, item.Quantity);

        orderRepository.Verify(r => r.AddAsync(It.Is<EcommerceOrder>(o =>
            o.PaymentTransactions.Count == 1 &&
            o.PaymentTransactions.Single().Status == PaymentStatus.Pending &&
            o.PaymentTransactions.Single().Provider == "MercadoPago"), It.IsAny<CancellationToken>()), Times.Once);
        cartRepository.Verify(r => r.Remove(cart), Times.Once);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── CreateOrderAsync: cart concurrency race ──────────────────────
    // bug-storefront-order-post-500-races-cart-upsert-xmin-delete: a concurrent
    // cart re-upsert committing between the order path's cart read and its
    // guarded cart DELETE bumps the xmin the DELETE is guarded with
    // (EcommerceCart.Version), the DELETE matches 0 rows and EF raises
    // DbUpdateConcurrencyException — which used to escape CreateOrderAsync and
    // surface as a 500 from POST /api/storefront/orders. The contract: absorb
    // one conflict with a fresh cart re-read (the re-read re-runs every
    // invariant, so a cart that can no longer support an order surfaces through
    // its usual typed exception, never a masked success); a conflict that
    // survives the retry budget maps to a typed conflict (HTTP 409), never a 500.

    private static CreateOrderRequest BuildValidOrderRequest() => new()
    {
        CartId = CartId,
        CustomerName = "Jane Doe",
        CustomerEmail = "jane@example.com",
        FulfillmentMethod = "Pickup"
    };

    private static void SetupAvailableStock(Mock<IStoreInventoryRepository> inventoryRepository)
    {
        inventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 50m, 0, DateTime.UtcNow)]);
    }

    [Fact]
    public async Task CreateOrder_CartUpsertRacesDelete_RetriesOnceWithFreshReadAndCompletes()
    {
        var (service, orderChangedPublisher) = CreateServiceWithPublisher(
            out var orderRepository, out _, out var inventoryRepository, out _, out var unitOfWork, out var cartRepository, out _, out _);

        var staleCart = BuildCart(BuildOrderItem());
        var freshCart = BuildCart(BuildOrderItem());
        cartRepository
            .SetupSequence(r => r.GetWithItemsAsync(CartId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(staleCart)
            .ReturnsAsync(freshCart);

        SetupAvailableStock(inventoryRepository);

        unitOfWork
            .SetupSequence(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("The database operation expected to affect 1 row(s), but actually affected 0 row(s)."))
            .ReturnsAsync(1);

        var result = await service.CreateOrderAsync(BuildValidOrderRequest(), StoreId);

        Assert.Equal("PendingPayment", result.Status);
        Assert.Equal(CartId, result.SourceCartId);

        // The retry re-read the cart from scratch and rebuilt the order graph
        // against it — same recovery shape as CartService's own conflict path.
        cartRepository.Verify(r => r.GetWithItemsAsync(CartId, It.IsAny<CancellationToken>()), Times.Exactly(2));
        unitOfWork.Verify(u => u.ClearChangeTracker(), Times.Once);
        orderRepository.Verify(r => r.AddAsync(It.IsAny<EcommerceOrder>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        cartRepository.Verify(r => r.Remove(It.IsAny<EcommerceCart>()), Times.Exactly(2));
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        orderChangedPublisher.Verify(
            p => p.PublishAsync(StoreId, result.Id, "PendingPayment", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task CreateOrder_RetryReReadFindsCartGone_ThrowsCartNotFoundInsteadOfConcurrencyError()
    {
        var service = CreateService(out _, out _, out var inventoryRepository, out _, out var unitOfWork, out var cartRepository, out _, out _);

        cartRepository
            .SetupSequence(r => r.GetWithItemsAsync(CartId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildCart(BuildOrderItem()))
            .ReturnsAsync((EcommerceCart?)null);

        SetupAvailableStock(inventoryRepository);

        unitOfWork
            .SetupSequence(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("The database operation expected to affect 1 row(s), but actually affected 0 row(s)."));

        // A retry is only sound while the re-read cart still satisfies the order
        // invariants; a cart consumed by another order surfaces through its
        // usual typed contract (HTTP 404) — never the raw EF concurrency
        // exception (a 500 today).
        await Assert.ThrowsAsync<CartNotFoundException>(() =>
            service.CreateOrderAsync(BuildValidOrderRequest(), StoreId));

        cartRepository.Verify(r => r.GetWithItemsAsync(CartId, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task CreateOrder_CartConflictPersistsAfterRetry_ThrowsTypedConflict()
    {
        var service = CreateService(out _, out _, out var inventoryRepository, out _, out var unitOfWork, out var cartRepository, out _, out _);

        // The cart itself stays orderable — the conflict is a writer that keeps
        // bumping the row version (e.g. the client's in-flight upsert series).
        cartRepository
            .Setup(r => r.GetWithItemsAsync(CartId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildCart(BuildOrderItem()));

        SetupAvailableStock(inventoryRepository);

        unitOfWork
            .SetupSequence(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("The database operation expected to affect 1 row(s), but actually affected 0 row(s)."))
            .ThrowsAsync(new DbUpdateConcurrencyException("The database operation expected to affect 1 row(s), but actually affected 0 row(s)."));

        // Retry budget exhausted: a typed conflict the controller maps to
        // HTTP 409 with a review-your-cart body — never a 500, and never a
        // third attempt.
        await Assert.ThrowsAsync<CartConcurrencyException>(() =>
            service.CreateOrderAsync(BuildValidOrderRequest(), StoreId));

        cartRepository.Verify(r => r.GetWithItemsAsync(CartId, It.IsAny<CancellationToken>()), Times.Exactly(2));
        unitOfWork.Verify(u => u.ClearChangeTracker(), Times.Once);
    }

    // ── UpdateOrderStatusAsync: not found & validation ───────────────

    [Fact]
    public async Task UpdateOrderStatus_OrderNotFound_Throws()
    {
        var service = CreateService(out var orderRepository, out _, out _, out _, out _, out _, out _, out _);

        orderRepository
            .Setup(r => r.GetWithItemsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EcommerceOrder?)null);

        await Assert.ThrowsAsync<OrderNotFoundException>(() =>
            service.UpdateOrderStatusAsync(Guid.NewGuid(), "Paid", null, StoreId));
    }

    [Fact]
    public async Task UpdateOrderStatus_OrderFromAnotherStore_Throws()
    {
        var service = CreateService(out var orderRepository, out _, out _, out _, out _, out _, out _, out _);

        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, OtherStoreId);
        SetupOrder(orderRepository, order);

        await Assert.ThrowsAsync<OrderNotFoundException>(() =>
            service.UpdateOrderStatusAsync(order.Id, "Paid", null, StoreId));
    }

    [Fact]
    public async Task UpdateOrderStatus_InvalidStatusValue_Throws()
    {
        var service = CreateService(out var orderRepository, out _, out _, out _, out _, out _, out _, out _);

        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        SetupOrder(orderRepository, order);

        var ex = await Assert.ThrowsAsync<InvalidStatusException>(() =>
            service.UpdateOrderStatusAsync(order.Id, "BogusStatus", null, StoreId));
        Assert.Equal("Invalid status value.", ex.Message);
    }

    [Fact]
    public async Task UpdateOrderStatus_InvalidTransition_ThrowsAndStateUnchanged()
    {
        var service = CreateService(out var orderRepository, out _, out _, out _, out _, out _, out _, out _);

        var order = BuildOrder(EcommerceOrderStatus.Draft, PaymentStatus.Pending);
        SetupOrder(orderRepository, order);

        var ex = await Assert.ThrowsAsync<InvalidStatusException>(() =>
            service.UpdateOrderStatusAsync(order.Id, "Fulfilled", null, StoreId));
        Assert.Equal("Invalid status transition from Draft to Fulfilled", ex.Message);
        Assert.Equal(EcommerceOrderStatus.Draft, order.Status);
    }

    // ── UpdateOrderStatusAsync: valid transitions ────────────────────

    [Fact]
    public async Task UpdateOrderStatus_PendingToPaid_AppliesTransitionPersistsAndCreatesSale()
    {
        var service = CreateService(out var orderRepository, out _, out var inventoryRepository, out _, out var unitOfWork, out _, out var saleService, out var stockVersionService);

        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        SetupOrder(orderRepository, order);

        var inventory = new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 10m, 0, DateTime.UtcNow);
        inventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([inventory]);

        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((operation, ct) => operation(ct));

        inventoryRepository
            .Setup(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var processedBy = Guid.NewGuid().ToString();
        var result = await service.UpdateOrderStatusAsync(order.Id, "Paid", processedBy, StoreId);

        Assert.Equal("Paid", result.Status);
        Assert.Equal("Paid", result.PaymentStatus);
        Assert.Equal(processedBy, result.ProcessedBy);

        inventoryRepository.Verify(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()), Times.Once);
        saleService.Verify(r => r.CreateSaleFromOrderAsync(order, processedBy, false), Times.Once);
        unitOfWork.Verify(r => r.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()), Times.Once);
        stockVersionService.Verify(v => v.BumpAsync(StoreId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateOrderStatus_PendingToPaid_InsufficientStock_Throws()
    {
        var service = CreateService(out var orderRepository, out _, out var inventoryRepository, out _, out var unitOfWork, out _, out _, out _);

        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        SetupOrder(orderRepository, order);

        inventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 1m, 0, DateTime.UtcNow)]);

        var ex = await Assert.ThrowsAsync<InsufficientStockException>(() =>
            service.UpdateOrderStatusAsync(order.Id, "Paid", null, StoreId));
        Assert.Equal("Insufficient stock for product Milk.", ex.Message);
        Assert.Equal(EcommerceOrderStatus.PendingPayment, order.Status);
        inventoryRepository.Verify(r => r.Update(It.IsAny<StoreInventory>()), Times.Never);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateOrderStatus_PendingToPaid_AtomicDeductFails_ThrowsInsufficientStock()
    {
        var service = CreateService(out var orderRepository, out _, out var inventoryRepository, out _, out var unitOfWork, out _, out var saleService, out var stockVersionService);

        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        SetupOrder(orderRepository, order);

        inventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 10m, 0, DateTime.UtcNow)]);

        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((operation, ct) => operation(ct));

        inventoryRepository
            .Setup(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var ex = await Assert.ThrowsAsync<InsufficientStockException>(() =>
            service.UpdateOrderStatusAsync(order.Id, "Paid", null, StoreId));
        Assert.Equal("Insufficient stock for product Milk.", ex.Message);
        saleService.Verify(r => r.CreateSaleFromOrderAsync(It.IsAny<EcommerceOrder>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
        stockVersionService.Verify(v => v.BumpAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateOrderStatus_PaidToFulfilled_AppliesTransitionWithoutSaleSideEffects()
    {
        var service = CreateService(out var orderRepository, out var saleRepository, out _, out _, out _, out _, out var saleService, out _);

        var order = BuildOrder(EcommerceOrderStatus.Paid, PaymentStatus.Paid);
        SetupOrder(orderRepository, order);

        var result = await service.UpdateOrderStatusAsync(order.Id, "Fulfilled", null, StoreId);

        Assert.Equal("Fulfilled", result.Status);
        saleService.Verify(r => r.CreateSaleFromOrderAsync(It.IsAny<EcommerceOrder>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
        saleRepository.Verify(r => r.GetByExternalIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateOrderStatus_PaidToCancelled_RestoresStockAndVoidsSale()
    {
        var service = CreateService(out var orderRepository, out var saleRepository, out var inventoryRepository, out var stockMovementRepository, out var unitOfWork, out _, out _, out var stockVersionService);

        var order = BuildOrder(EcommerceOrderStatus.Paid, PaymentStatus.Paid);
        SetupOrder(orderRepository, order);

        // #759 (Security P3): the restore is claimed once via StockRestoredAt and applied
        // with an atomic SQL increment instead of a tracked read-modify-write.
        orderRepository
            .Setup(r => r.TryClaimStockRestoreAsync(order.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        inventoryRepository
            .Setup(r => r.TryRestoreStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var sale = new Sale(Guid.NewGuid(), order.Id, StoreId, "R-0001", null, null, 100m, 10m, 110m, 0m, 0m, SaleStatus.Completed, DateTime.UtcNow);
        saleRepository
            .Setup(r => r.GetByExternalIdAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sale);

        var result = await service.UpdateOrderStatusAsync(order.Id, "Cancelled", null, StoreId);

        Assert.Equal("Cancelled", result.Status);
        Assert.Equal("Refunded", result.PaymentStatus);
        Assert.Equal(SaleStatus.Voided, sale.Status);

        inventoryRepository.Verify(r => r.TryRestoreStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()), Times.Once);
        inventoryRepository.Verify(r => r.Update(It.IsAny<StoreInventory>()), Times.Never);
        saleRepository.Verify(r => r.Update(sale), Times.Once);
        stockMovementRepository.Verify(r => r.AddAsync(It.Is<StockMovement>(m =>
            m.ProductId == ProductId && m.StoreId == StoreId && m.Quantity == 2m && m.Type == MovementType.Inbound
            && m.EcommerceOrderId == order.Id && m.Reason == StockMovementReason.OrderStockRestore),
            It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        stockVersionService.Verify(v => v.BumpAsync(StoreId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateOrderStatus_PaidToCancelled_RestoreAlreadyClaimed_DoesNotRestoreAgain()
    {
        var service = CreateService(out var orderRepository, out var saleRepository, out var inventoryRepository, out var stockMovementRepository, out _, out _, out _, out _);

        var order = BuildOrder(EcommerceOrderStatus.Paid, PaymentStatus.Paid);
        SetupOrder(orderRepository, order);
        orderRepository
            .Setup(r => r.TryClaimStockRestoreAsync(order.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        await service.UpdateOrderStatusAsync(order.Id, "Cancelled", null, StoreId);

        inventoryRepository.Verify(r => r.TryRestoreStockAtomicallyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
        stockMovementRepository.Verify(r => r.AddAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateOrderStatus_PendingToCancelled_DoesNotTouchStockOrSale()
    {
        var service = CreateService(out var orderRepository, out var saleRepository, out var inventoryRepository, out var stockMovementRepository, out _, out _, out _, out var stockVersionService);

        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        SetupOrder(orderRepository, order);

        var inventory = new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 5m, 0, DateTime.UtcNow);
        inventoryRepository
            .Setup(r => r.GetByStoreAndProductAsync(StoreId, ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(inventory);

        var result = await service.UpdateOrderStatusAsync(order.Id, "Cancelled", null, StoreId);

        Assert.Equal("Cancelled", result.Status);
        Assert.Equal(5m, inventory.Stock);
        inventoryRepository.Verify(r => r.Update(It.IsAny<StoreInventory>()), Times.Never);
        stockMovementRepository.Verify(r => r.AddAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()), Times.Never);
        saleRepository.Verify(r => r.GetByExternalIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        stockVersionService.Verify(v => v.BumpAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── UpdatePaymentStatusAsync: paid bump ─────────────────────────

    [Fact]
    public async Task UpdatePaymentStatus_Paid_BumpsStockVersion()
    {
        var service = CreateService(out var orderRepository, out _, out var inventoryRepository, out _, out var unitOfWork, out _, out var saleService, out var stockVersionService);

        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        order.PaymentTransactions =
        [
            new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow)
        ];
        SetupOrder(orderRepository, order);
        orderRepository
            .Setup(r => r.GetWithTransactionsAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);

        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((operation, ct) => operation(ct));

        inventoryRepository
            .Setup(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await service.UpdatePaymentStatusAsync(order.Id, "Paid");

        Assert.Equal("Paid", result.Status);
        saleService.Verify(r => r.CreateSaleFromOrderAsync(order, null, false), Times.Once);
        stockVersionService.Verify(v => v.BumpAsync(StoreId, It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── GetOrderByIdAsync: multi-tenant scoping ──────────────────────

    [Fact]
    public async Task GetOrderById_OrderFromAnotherStore_ReturnsNull()
    {
        var service = CreateService(out var orderRepository, out _, out _, out _, out _, out _, out _, out _);

        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, OtherStoreId);
        SetupOrder(orderRepository, order);

        var result = await service.GetOrderByIdAsync(order.Id, StoreId);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetOrderById_StoreMatches_ReturnsMappedDto()
    {
        var service = CreateService(out var orderRepository, out _, out _, out _, out _, out _, out _, out _);

        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        SetupOrder(orderRepository, order);

        var result = await service.GetOrderByIdAsync(order.Id, StoreId);

        Assert.NotNull(result);
        Assert.Equal(order.Id, result.Id);
        Assert.Equal("PendingPayment", result.Status);
        var item = Assert.Single(result.Items);
        Assert.Equal("Milk", item.ProductName);
    }

    // ── Stock reservation (task-storefront-stock-reservation) ─────────

    private static CreateOrderRequest PickupRequest() => new()
    {
        CartId = CartId,
        CustomerName = "Jane Doe",
        CustomerEmail = "jane@example.com",
        FulfillmentMethod = "Pickup"
    };

    private static void SetupCartWithStock(Mock<ICartRepository> cartRepository, Mock<IStoreInventoryRepository> inventoryRepository, decimal stock)
    {
        cartRepository
            .Setup(r => r.GetWithItemsAsync(CartId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildCart(BuildOrderItem()));
        inventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, stock, 0, DateTime.UtcNow)]);
    }

    [Fact]
    public async Task CreateOrder_ReservesStockAtomically_AndMarksOrderReserved()
    {
        var service = CreateService(out var orderRepository, out _, out var inventoryRepository, out var movements, out var unitOfWork, out var cartRepository, out _, out var stockVersion);
        SetupCartWithStock(cartRepository, inventoryRepository, 50m);
        EcommerceOrder? added = null;
        orderRepository.Setup(r => r.AddAsync(It.IsAny<EcommerceOrder>(), It.IsAny<CancellationToken>()))
            .Callback<EcommerceOrder, CancellationToken>((o, _) => added = o);

        await service.CreateOrderAsync(PickupRequest(), StoreId);

        inventoryRepository.Verify(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()), Times.Once);
        Assert.NotNull(added);
        Assert.True(added!.StockReserved);
        movements.Verify(m => m.AddAsync(It.Is<StockMovement>(x => x.Type == MovementType.Outbound && x.Quantity == 2m), It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()), Times.Once);
        stockVersion.Verify(v => v.BumpAsync(StoreId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateOrder_LastUnitTakenConcurrently_FailsWithoutCreatingOrder()
    {
        // The pre-check saw stock, but the guarded deduction lost the race (a POS sale
        // or another online order took the units first): no oversell, no order.
        var service = CreateService(out var orderRepository, out _, out var inventoryRepository, out _, out _, out var cartRepository, out _, out _);
        SetupCartWithStock(cartRepository, inventoryRepository, 2m);
        inventoryRepository
            .Setup(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateOrderAsync(PickupRequest(), StoreId));

        Assert.Contains("no longer available", ex.Message);
        orderRepository.Verify(r => r.AddAsync(It.IsAny<EcommerceOrder>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateOrderStatus_ToPaid_ReservedOrder_DoesNotDeductTwice()
    {
        var service = CreateService(out var orderRepository, out _, out var inventoryRepository, out _, out _, out _, out var saleService, out _);
        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        order.MarkStockReserved();
        SetupOrder(orderRepository, order);
        orderRepository.Setup(r => r.TryConsumeStockReservationAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await service.UpdateOrderStatusAsync(order.Id, "Paid", null, StoreId);

        Assert.Equal("Paid", result.Status);
        inventoryRepository.Verify(r => r.TryDeductStockAtomicallyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
        // The free-stock pre-check is skipped: the order already holds its units.
        inventoryRepository.Verify(r => r.GetByStoreProductIdsAsync(It.IsAny<Guid>(), It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
        saleService.Verify(s => s.CreateSaleFromOrderAsync(order, null, true), Times.Once);
    }

    [Fact]
    public async Task UpdatePaymentStatus_Approved_ReservedOrder_DoesNotDeductTwice()
    {
        var service = CreateService(out var orderRepository, out _, out var inventoryRepository, out _, out _, out _, out _, out _);
        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        order.MarkStockReserved();
        order.PaymentTransactions = [new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow)];
        orderRepository.Setup(r => r.GetWithTransactionsAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);
        SetupOrder(orderRepository, order);
        orderRepository.Setup(r => r.TryConsumeStockReservationAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await service.UpdatePaymentStatusAsync(order.Id, "ref-1", "approved");

        Assert.Equal("Paid", result.Status);
        inventoryRepository.Verify(r => r.TryDeductStockAtomicallyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateOrderStatus_CancelPendingReserved_RestoresStock()
    {
        var service = CreateService(out var orderRepository, out _, out var inventoryRepository, out var movements, out _, out _, out _, out var stockVersion);
        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        order.MarkStockReserved();
        SetupOrder(orderRepository, order);
        orderRepository.Setup(r => r.TryConsumeStockReservationAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await service.UpdateOrderStatusAsync(order.Id, "Cancelled", null, StoreId);

        Assert.Equal("Cancelled", result.Status);
        inventoryRepository.Verify(r => r.TryRestoreStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()), Times.Once);
        movements.Verify(m => m.AddAsync(It.Is<StockMovement>(x => x.Type == MovementType.Inbound), It.IsAny<CancellationToken>()), Times.Once);
        stockVersion.Verify(v => v.BumpAsync(StoreId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateOrderStatus_CancelPending_ReservationAlreadyConsumed_DoesNotRestoreTwice()
    {
        var service = CreateService(out var orderRepository, out _, out var inventoryRepository, out _, out _, out _, out _, out _);
        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        order.MarkStockReserved();
        SetupOrder(orderRepository, order);
        orderRepository.Setup(r => r.TryConsumeStockReservationAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await service.UpdateOrderStatusAsync(order.Id, "Cancelled", null, StoreId);

        inventoryRepository.Verify(r => r.TryRestoreStockAtomicallyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateOrderStatus_CancelLegacyPendingOrder_NoReservation_DoesNotTouchStock()
    {
        // Orders placed before this change have StockReserved=false (migration default).
        var service = CreateService(out var orderRepository, out _, out var inventoryRepository, out _, out _, out _, out _, out _);
        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        SetupOrder(orderRepository, order);

        await service.UpdateOrderStatusAsync(order.Id, "Cancelled", null, StoreId);

        orderRepository.Verify(r => r.TryConsumeStockReservationAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        inventoryRepository.Verify(r => r.TryRestoreStockAtomicallyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdatePaymentStatus_Rejected_ReleasesReservation()
    {
        var service = CreateService(out var orderRepository, out _, out var inventoryRepository, out _, out _, out _, out _, out _);
        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        order.MarkStockReserved();
        order.PaymentTransactions = [new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow)];
        orderRepository.Setup(r => r.GetWithTransactionsAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);
        SetupOrder(orderRepository, order);
        orderRepository.Setup(r => r.TryConsumeStockReservationAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await service.UpdatePaymentStatusAsync(order.Id, "ref-1", "rejected");

        Assert.Equal("Failed", result.Status);
        inventoryRepository.Verify(r => r.TryRestoreStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExpireStaleReservations_CancelsEachExpiredOrder_AndReleasesStock()
    {
        var service = CreateService(out var orderRepository, out _, out var inventoryRepository, out _, out _, out _, out _, out _);
        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        order.MarkStockReserved();
        SetupOrder(orderRepository, order);
        orderRepository
            .Setup(r => r.GetExpiredStockReservationsAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync([(order.Id, StoreId)]);
        orderRepository.Setup(r => r.TryConsumeStockReservationAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var cancelled = await service.ExpireStaleReservationsAsync(TimeSpan.FromMinutes(60), TimeSpan.FromHours(24));

        Assert.Equal(1, cancelled);
        Assert.Equal(EcommerceOrderStatus.Cancelled, order.Status);
        inventoryRepository.Verify(r => r.TryRestoreStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExpireStaleReservations_OrderPaidConcurrently_IsSkipped()
    {
        var service = CreateService(out var orderRepository, out _, out _, out _, out _, out _, out _, out _);
        var order = BuildOrder(EcommerceOrderStatus.Fulfilled, PaymentStatus.Paid);
        SetupOrder(orderRepository, order);
        orderRepository
            .Setup(r => r.GetExpiredStockReservationsAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), 100, It.IsAny<CancellationToken>()))
            .ReturnsAsync([(Guid.NewGuid(), StoreId)]);

        var cancelled = await service.ExpireStaleReservationsAsync(TimeSpan.FromMinutes(60), TimeSpan.FromHours(24));

        Assert.Equal(0, cancelled);
    }
    // ── Tax kill-switch on stale carts (bug-taxes-flag-stale-cart-order) ──

    private async Task<(EcommerceOrderDto Result, EcommerceOrder? Saved)> PlaceOrderFromTaxedCartAsync(ITaxPolicy? taxPolicy, string paymentMethod = "Card")
    {
        var (service, _) = CreateServiceWithPublisher(out var orderRepository, out _, out var inventoryRepository, out _, out _, out var cartRepository, out _, out _, taxPolicy);

        // Cart persisted while taxes were ON: 2 x 4850 net + 21% IVA.
        var cart = new EcommerceCart(CartId, StoreId, DateTime.UtcNow, "jane@example.com", 9700m, 2037m, 11737m);
        cart.Items =
        [
            new EcommerceCartItem(Guid.NewGuid(), ProductId, "Yerba", "779", 4850m, 2m, 0.21m, 9700m, 2037m, 11737m)
        ];
        cartRepository.Setup(r => r.GetWithItemsAsync(CartId, It.IsAny<CancellationToken>())).ReturnsAsync(cart);
        inventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 50m, 0, DateTime.UtcNow)]);

        EcommerceOrder? saved = null;
        orderRepository
            .Setup(r => r.AddAsync(It.IsAny<EcommerceOrder>(), It.IsAny<CancellationToken>()))
            .Callback<EcommerceOrder, CancellationToken>((o, _) => saved = o)
            .Returns(Task.CompletedTask);

        var result = await service.CreateOrderAsync(new CreateOrderRequest
        {
            CartId = CartId,
            CustomerName = "Jane Doe",
            CustomerEmail = "jane@example.com",
            FulfillmentMethod = "Pickup",
            PaymentMethod = paymentMethod
        }, StoreId);
        return (result, saved);
    }

    [Fact]
    public async Task CreateOrder_TaxesDisabled_StaleTaxedCart_ChargesNoIva()
    {
        var (result, saved) = await PlaceOrderFromTaxedCartAsync(new ArggonStores.Tests.Common.EnabledTaxPolicyStub(false));

        Assert.Equal(9700m, result.SubTotal);
        Assert.Equal(0m, result.TaxTotal);
        Assert.Equal(9700m, result.Total);
        var line = Assert.Single(result.Items);
        Assert.Equal(0m, line.TaxRate);
        Assert.Equal(0m, line.LineTaxTotal);
        Assert.Equal(9700m, line.LineTotal);
        Assert.NotNull(saved);
        Assert.Equal(9700m, Assert.Single(saved!.PaymentTransactions).Amount);
    }

    [Fact]
    public async Task CreateOrder_TaxesEnabled_CopiesCartIva()
    {
        var (result, saved) = await PlaceOrderFromTaxedCartAsync(new ArggonStores.Tests.Common.EnabledTaxPolicyStub(true));

        Assert.Equal(2037m, result.TaxTotal);
        Assert.Equal(11737m, result.Total);
        Assert.Equal(0.21m, Assert.Single(result.Items).TaxRate);
        Assert.Equal(11737m, Assert.Single(saved!.PaymentTransactions).Amount);
    }

    [Fact]
    public async Task CreateOrder_NoTaxPolicy_KeepsLegacyCopyBehaviour()
    {
        var (result, _) = await PlaceOrderFromTaxedCartAsync(null, "Cash");

        Assert.Equal(2037m, result.TaxTotal);
        Assert.Equal(11737m, result.Total);
    }
}
