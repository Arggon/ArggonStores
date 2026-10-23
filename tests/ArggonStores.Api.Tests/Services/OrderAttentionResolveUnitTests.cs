using ArggonStores.Application.Common;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Sales;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using Moq;

namespace ArggonStores.Tests.Services;

// #758: Manager-facing attention flag (resolve, staff mapping, hub event, single-query reload).
public class OrderAttentionResolveUnitTests
{
    private static readonly Guid StoreId = Guid.NewGuid();

    private sealed class Harness
    {
        public Mock<IOrderRepository> Orders { get; } = new();
        public Mock<IUnitOfWork> UnitOfWork { get; } = new();
        public Mock<IOrderChangedPublisher> Publisher { get; } = new();
        public OrderService Service { get; }

        public Harness(EcommerceOrder order)
        {
            UnitOfWork
                .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
                .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((op, ct) => op(ct));
            Orders.Setup(r => r.GetWithItemsAndTransactionsAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);
            Orders.Setup(r => r.GetWithTransactionsAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);
            Orders.Setup(r => r.GetWithItemsAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);
            Orders.Setup(r => r.LockStatusForUpdateAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(() => order.Status);

            Service = new OrderService(
                Orders.Object,
                new Mock<ISaleRepository>().Object,
                new Mock<IStoreInventoryRepository>().Object,
                new Mock<IStockMovementRepository>().Object,
                UnitOfWork.Object,
                new Mock<ICartRepository>().Object,
                new Mock<ISaleService>().Object,
                new Mock<IStockVersionService>().Object,
                Publisher.Object,
                new Mock<IDbExceptionInspector>().Object);
        }
    }

    private static EcommerceOrder BuildOrder(EcommerceOrderStatus status, PaymentStatus paymentStatus)
    {
        var order = new EcommerceOrder(
            Guid.NewGuid(), StoreId, Guid.NewGuid(), "order-token", "Jane Doe", "jane@example.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null, 100m, 10m, 110m, DateTime.UtcNow,
            status, paymentStatus, paymentStatus == PaymentStatus.Paid ? DateTime.UtcNow : null);
        order.Items = [new EcommerceOrderItem(Guid.NewGuid(), Guid.NewGuid(), "Leche", "1", 10m, 2m, 0.21m, 20m, 4.2m, 24.2m)];
        return order;
    }

    private static void AddPaidRow(EcommerceOrder order, string paymentId, decimal amount = 110m)
    {
        var row = new PaymentTransaction(Guid.NewGuid(), order.Id, "MercadoPago", amount, PaymentStatus.Pending, DateTime.UtcNow.AddMinutes(-5), "pref-" + paymentId);
        row.RecordProviderPayment(paymentId, PaymentStatus.Paid, "approved", DateTime.UtcNow.AddMinutes(-4));
        order.PaymentTransactions.Add(row);
    }

    [Fact]
    public async Task Resolve_ActiveFlag_SetsResolvedAtAndBy_PublishesHubEvent()
    {
        var order = BuildOrder(EcommerceOrderStatus.Cancelled, PaymentStatus.Paid);
        order.RaiseAttention(OrderAttentionReason.RefundRequired, DateTime.UtcNow.AddMinutes(-1));
        var manager = Guid.NewGuid();
        var h = new Harness(order);

        var dto = await h.Service.ResolveAttentionAsync(order.Id, StoreId, manager);

        Assert.False(order.NeedsAttention);
        Assert.Equal(manager, order.AttentionResolvedBy);
        Assert.NotNull(order.AttentionResolvedAt);
        Assert.Equal(OrderAttentionReason.RefundRequired, order.AttentionReason);
        Assert.False(dto.NeedsAttention);
        Assert.Equal("RefundRequired", dto.AttentionReason);
        Assert.NotNull(dto.AttentionResolvedAt);
        h.Orders.Verify(r => r.LockStatusForUpdateAsync(order.Id, It.IsAny<CancellationToken>()), Times.Once);
        h.UnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        h.Publisher.Verify(p => p.PublishAsync(StoreId, order.Id, "Cancelled", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Resolve_NoActiveFlag_Throws409_NoWriteNoEvent()
    {
        var order = BuildOrder(EcommerceOrderStatus.Paid, PaymentStatus.Paid);
        var h = new Harness(order);

        await Assert.ThrowsAsync<OrderConcurrencyException>(() => h.Service.ResolveAttentionAsync(order.Id, StoreId, Guid.NewGuid()));

        h.UnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        h.Publisher.Verify(p => p.PublishAsync(It.IsAny<Guid?>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Resolve_OtherStoresOrder_IsNotFound_NoWrite()
    {
        var order = BuildOrder(EcommerceOrderStatus.Cancelled, PaymentStatus.Paid);
        order.RaiseAttention(OrderAttentionReason.RefundRequired, DateTime.UtcNow);
        var h = new Harness(order);

        await Assert.ThrowsAsync<OrderNotFoundException>(() => h.Service.ResolveAttentionAsync(order.Id, Guid.NewGuid(), Guid.NewGuid()));

        Assert.True(order.NeedsAttention);
        h.UnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Resolve_UnknownOrder_IsNotFound()
    {
        var order = BuildOrder(EcommerceOrderStatus.Cancelled, PaymentStatus.Paid);
        var h = new Harness(order);

        await Assert.ThrowsAsync<OrderNotFoundException>(() => h.Service.ResolveAttentionAsync(Guid.NewGuid(), StoreId, Guid.NewGuid()));
    }

    [Fact]
    public async Task GetOrderById_StaffDto_CarriesFlagAndEveryPaymentId()
    {
        var order = BuildOrder(EcommerceOrderStatus.Paid, PaymentStatus.Paid);
        AddPaidRow(order, "111");
        AddPaidRow(order, "222", 20000m);
        order.RaiseAttention(OrderAttentionReason.DoubleCharge, DateTime.UtcNow);
        var h = new Harness(order);

        var dto = await h.Service.GetOrderByIdAsync(order.Id, StoreId);

        Assert.NotNull(dto);
        Assert.True(dto!.NeedsAttention);
        Assert.Equal("DoubleCharge", dto.AttentionReason);
        Assert.Equal(["111", "222"], dto.Payments.Select(p => p.PaymentId));
        Assert.Equal(20000m, dto.Payments[1].Amount);
        // Single query (#758 AC): loaded with Items and PaymentTransactions together.
        h.Orders.Verify(r => r.GetWithItemsAndTransactionsAsync(order.Id, It.IsAny<CancellationToken>()), Times.Once);
        h.Orders.Verify(r => r.GetWithItemsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PaidAfterCancellation_RaisesRefundRequired_PublishesHubEvent_ReloadsWithOneQuery()
    {
        var order = BuildOrder(EcommerceOrderStatus.Cancelled, PaymentStatus.Pending);
        order.PaymentTransactions.Add(new PaymentTransaction(Guid.NewGuid(), order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow.AddMinutes(-5), "pref-1"));
        var h = new Harness(order);
        h.Orders.Invocations.Clear();

        await Assert.ThrowsAsync<PaymentAfterCancellationException>(
            () => h.Service.UpdatePaymentStatusAsync(order.Id, "999", nameof(PaymentStatus.Paid), "approved"));

        Assert.Equal(OrderAttentionReason.RefundRequired, order.AttentionReason);
        h.Publisher.Verify(p => p.PublishAsync(StoreId, order.Id, "Cancelled", It.IsAny<CancellationToken>()), Times.Once);
        // Inside the transaction delegate the order is reloaded with exactly one query.
        h.Orders.Verify(r => r.GetWithItemsAndTransactionsAsync(order.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task FlagPaidAfterCancellation_OrderLeftCancelledUnderLock_Returns409_NoWrite()
    {
        var order = BuildOrder(EcommerceOrderStatus.Cancelled, PaymentStatus.Pending);
        order.PaymentTransactions.Add(new PaymentTransaction(Guid.NewGuid(), order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow.AddMinutes(-5), "pref-1"));
        var h = new Harness(order);
        // Loaded as Cancelled, but another writer moved it before the FOR UPDATE lock.
        h.Orders.Setup(r => r.LockStatusForUpdateAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(EcommerceOrderStatus.PendingPayment);

        await Assert.ThrowsAsync<OrderConcurrencyException>(
            () => h.Service.UpdatePaymentStatusAsync(order.Id, "999", nameof(PaymentStatus.Paid), "approved"));

        Assert.Equal(OrderAttentionReason.None, order.AttentionReason);
        h.UnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        h.Publisher.Verify(p => p.PublishAsync(It.IsAny<Guid?>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Domain_ResolveAttention_OnlyWhenActive_NewReasonReopens()
    {
        var order = BuildOrder(EcommerceOrderStatus.Cancelled, PaymentStatus.Paid);
        Assert.False(order.ResolveAttention(Guid.NewGuid(), DateTime.UtcNow));

        order.RaiseAttention(OrderAttentionReason.InMediation, DateTime.UtcNow);
        Assert.True(order.NeedsAttention);
        Assert.True(order.ResolveAttention(Guid.NewGuid(), DateTime.UtcNow));
        Assert.False(order.NeedsAttention);
        Assert.False(order.ResolveAttention(Guid.NewGuid(), DateTime.UtcNow));

        order.RaiseAttention(OrderAttentionReason.PartialRefund, DateTime.UtcNow);
        Assert.True(order.NeedsAttention);
        Assert.Null(order.AttentionResolvedBy);
    }
}
