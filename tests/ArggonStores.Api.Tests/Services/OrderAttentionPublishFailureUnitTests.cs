using Microsoft.Extensions.Logging.Abstractions;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Application.Common;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Sales;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using Moq;

namespace ArggonStores.Tests.Services;

// #792: a throwing order-changed hub publish must not replace the paid-after-cancellation
// exception at any of the three call sites (load-time flag, race on first payment, race
// on an already-paid order).
public class OrderAttentionPublishFailureUnitTests
{
    private static readonly Guid StoreId = Guid.NewGuid();

    private static EcommerceOrder BuildOrder(EcommerceOrderStatus status, PaymentStatus paymentStatus)
    {
        var order = new EcommerceOrder(
            Guid.NewGuid(), StoreId, Guid.NewGuid(), "order-token", "Jane Doe", "jane@example.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null, 100m, 10m, 110m, DateTime.UtcNow,
            status, paymentStatus, paymentStatus == PaymentStatus.Paid ? DateTime.UtcNow : null);
        order.Items = [new EcommerceOrderItem(Guid.NewGuid(), Guid.NewGuid(), "Leche", "1", 10m, 2m, 0.21m, 20m, 4.2m, 24.2m)];
        return order;
    }

    private static (OrderService Service, Mock<IOrderChangedPublisher> Publisher) Create(EcommerceOrder order, EcommerceOrderStatus lockedStatus, Exception? publishError = null)
    {
        var orders = new Mock<IOrderRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var publisher = new Mock<IOrderChangedPublisher>();
        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((op, ct) => op(ct));
        orders.Setup(r => r.GetWithItemsAndTransactionsAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);
        orders.Setup(r => r.GetWithTransactionsAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);
        orders.Setup(r => r.GetWithItemsAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);
        orders.Setup(r => r.LockStatusForUpdateAsync(order.Id, order.StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(lockedStatus);
        publisher
            .Setup(p => p.PublishAsync(It.IsAny<Guid?>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(publishError ?? new InvalidOperationException("hub down"));

        var service = new OrderService(
            orders.Object,
            new Mock<ISaleRepository>().Object,
            new Mock<IStoreInventoryRepository>().Object,
            new Mock<IStockMovementRepository>().Object,
            unitOfWork.Object,
            new Mock<ICartRepository>().Object,
            new Mock<ISaleService>().Object,
            new Mock<IStockVersionService>().Object,
            publisher.Object,
            new Mock<IDbExceptionInspector>().Object,
            new TenantContext(NullLogger<TenantContext>.Instance));
        return (service, publisher);
    }

    private static async Task AssertPaidAfterCancellationSurvives(EcommerceOrder order, EcommerceOrderStatus lockedStatus)
    {
        var (service, publisher) = Create(order, lockedStatus);

        await Assert.ThrowsAsync<PaymentAfterCancellationException>(
            () => service.UpdatePaymentStatusAsync(order.Id, "999", nameof(PaymentStatus.Paid), "approved"));

        Assert.Equal(OrderAttentionReason.RefundRequired, order.AttentionReason);
        publisher.Verify(p => p.PublishAsync(StoreId, order.Id, "Cancelled", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task LoadedCancelled_PublisherThrows_StillThrowsPaidAfterCancellation()
    {
        var order = BuildOrder(EcommerceOrderStatus.Cancelled, PaymentStatus.Pending);
        order.PaymentTransactions.Add(new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow.AddMinutes(-5), "pref-1"));

        await AssertPaidAfterCancellationSurvives(order, EcommerceOrderStatus.Cancelled);
    }

    [Fact]
    public async Task CancelWinsRaceOnFirstPayment_PublisherThrows_StillThrowsPaidAfterCancellation()
    {
        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        order.PaymentTransactions.Add(new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow.AddMinutes(-5), "pref-1"));

        await AssertPaidAfterCancellationSurvives(order, EcommerceOrderStatus.Cancelled);
    }

    [Fact]
    public async Task CancelWinsRaceOnPaidOrder_PublisherThrows_StillThrowsPaidAfterCancellation()
    {
        var order = BuildOrder(EcommerceOrderStatus.Paid, PaymentStatus.Paid);
        var row = new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow.AddMinutes(-5), "pref-111");
        row.RecordProviderPayment("111", PaymentStatus.Paid, "approved", DateTime.UtcNow.AddMinutes(-4));
        order.PaymentTransactions.Add(row);

        await AssertPaidAfterCancellationSurvives(order, EcommerceOrderStatus.Cancelled);
    }

    [Fact]
    public async Task PublisherCancelled_PropagatesOperationCanceledException()
    {
        var order = BuildOrder(EcommerceOrderStatus.Cancelled, PaymentStatus.Pending);
        order.PaymentTransactions.Add(new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow.AddMinutes(-5), "pref-1"));
        var (service, _) = Create(order, EcommerceOrderStatus.Cancelled, new OperationCanceledException());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.UpdatePaymentStatusAsync(order.Id, "999", nameof(PaymentStatus.Paid), "approved"));
    }
}
