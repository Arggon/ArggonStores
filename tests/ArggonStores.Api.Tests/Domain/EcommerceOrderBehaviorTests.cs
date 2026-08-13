using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

public class EcommerceOrderBehaviorTests
{
    private static readonly Guid StoreId = Guid.NewGuid();

    [Fact]
    public void TransitionTo_PendingPaymentToPaid_SetsPaidPaymentStatusAndPaidAt()
    {
        var order = new EcommerceOrder(StoreId, EcommerceOrderStatus.PendingPayment);

        order.TransitionTo(EcommerceOrderStatus.Paid);

        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
        Assert.NotNull(order.PaidAt);
    }

    [Fact]
    public void TransitionTo_DraftToFulfilled_ThrowsAndStatusUnchanged()
    {
        var order = new EcommerceOrder(null, EcommerceOrderStatus.Draft);

        var ex = Assert.Throws<InvalidStatusException>(() => order.TransitionTo(EcommerceOrderStatus.Fulfilled));

        Assert.Equal("Invalid status transition from Draft to Fulfilled", ex.Message);
        Assert.Equal(EcommerceOrderStatus.Draft, order.Status);
    }

    [Fact]
    public void TransitionTo_PaidWithoutStore_Throws()
    {
        var order = new EcommerceOrder(null, EcommerceOrderStatus.PendingPayment);

        var ex = Assert.Throws<DomainValidationException>(() => order.TransitionTo(EcommerceOrderStatus.Paid));

        Assert.Equal("Order must be associated with a store to be paid.", ex.Message);
        Assert.Equal(EcommerceOrderStatus.PendingPayment, order.Status);
        Assert.NotEqual(PaymentStatus.Paid, order.PaymentStatus);
    }

    [Fact]
    public void TransitionTo_PendingPaymentToCancelled_SetsCancelled()
    {
        var order = new EcommerceOrder(null, EcommerceOrderStatus.PendingPayment);

        order.TransitionTo(EcommerceOrderStatus.Cancelled);

        Assert.Equal(EcommerceOrderStatus.Cancelled, order.Status);
    }

    [Fact]
    public void TransitionTo_PaidToFulfilled_SetsFulfilled()
    {
        var order = new EcommerceOrder(StoreId, EcommerceOrderStatus.Paid);

        order.TransitionTo(EcommerceOrderStatus.Fulfilled);

        Assert.Equal(EcommerceOrderStatus.Fulfilled, order.Status);
    }

    [Fact]
    public void TransitionTo_FulfilledToCancelled_SetsCancelled()
    {
        var order = new EcommerceOrder(StoreId, EcommerceOrderStatus.Fulfilled);

        order.TransitionTo(EcommerceOrderStatus.Cancelled);

        Assert.Equal(EcommerceOrderStatus.Cancelled, order.Status);
    }

    [Fact]
    public void TransitionTo_FromCancelled_RejectsAnyTransition()
    {
        var order = new EcommerceOrder(null, EcommerceOrderStatus.Cancelled);

        Assert.Throws<InvalidStatusException>(() => order.TransitionTo(EcommerceOrderStatus.Fulfilled));

        Assert.Equal(EcommerceOrderStatus.Cancelled, order.Status);
    }

    [Fact]
    public void TransitionTo_SameStatus_IsAllowed()
    {
        var order = new EcommerceOrder(null, EcommerceOrderStatus.Draft);

        order.TransitionTo(EcommerceOrderStatus.Draft);

        Assert.Equal(EcommerceOrderStatus.Draft, order.Status);
    }

    [Fact]
    public void ApplyPaymentStatus_PaidOnPendingPaymentOrder_SetsPaid()
    {
        var order = new EcommerceOrder(StoreId, EcommerceOrderStatus.PendingPayment);

        order.ApplyPaymentStatus(PaymentStatus.Paid);

        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
        Assert.NotNull(order.PaidAt);
    }

    [Fact]
    public void ApplyPaymentStatus_PaidWithCompletedAt_UsesProvidedTimestamp()
    {
        var order = new EcommerceOrder(StoreId, EcommerceOrderStatus.PendingPayment);
        var completedAt = new DateTime(2026, 1, 15, 12, 30, 0, DateTimeKind.Utc);

        order.ApplyPaymentStatus(PaymentStatus.Paid, completedAt);

        Assert.Equal(completedAt, order.PaidAt);
    }

    [Fact]
    public void ApplyPaymentStatus_PaidWithoutStore_Throws()
    {
        var order = new EcommerceOrder(null, EcommerceOrderStatus.PendingPayment);

        var ex = Assert.Throws<DomainValidationException>(() => order.ApplyPaymentStatus(PaymentStatus.Paid));

        Assert.Equal("Order must be associated with a store to be paid.", ex.Message);
        Assert.Equal(EcommerceOrderStatus.PendingPayment, order.Status);
    }

    [Fact]
    public void ApplyPaymentStatus_NonPaidOnPaidOrder_Throws()
    {
        var order = new EcommerceOrder(StoreId, EcommerceOrderStatus.Paid);

        var ex = Assert.Throws<DomainValidationException>(() => order.ApplyPaymentStatus(PaymentStatus.Failed));

        Assert.Equal("Paid orders cannot be moved to a non-paid payment status.", ex.Message);
        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
    }

    [Fact]
    public void ApplyPaymentStatus_OnCancelledOrder_Throws()
    {
        var order = new EcommerceOrder(null, EcommerceOrderStatus.Cancelled);

        var ex = Assert.Throws<DomainValidationException>(() => order.ApplyPaymentStatus(PaymentStatus.Pending));

        Assert.Equal("Cannot update payment status for an order that is already cancelled or fulfilled", ex.Message);
    }

    [Fact]
    public void ApplyPaymentStatus_OnFulfilledOrder_Throws()
    {
        var order = new EcommerceOrder(StoreId, EcommerceOrderStatus.Fulfilled);

        var ex = Assert.Throws<DomainValidationException>(() => order.ApplyPaymentStatus(PaymentStatus.Paid));

        Assert.Equal("Cannot update payment status for an order that is already cancelled or fulfilled", ex.Message);
    }

    [Fact]
    public void ApplyPaymentStatus_Pending_MapsOrderToPendingPayment()
    {
        var order = new EcommerceOrder(null, EcommerceOrderStatus.Draft);

        order.ApplyPaymentStatus(PaymentStatus.Pending);

        Assert.Equal(PaymentStatus.Pending, order.PaymentStatus);
        Assert.Equal(EcommerceOrderStatus.PendingPayment, order.Status);
    }

    [Fact]
    public void ApplyPaymentStatus_Failed_MapsOrderToFailed()
    {
        var order = new EcommerceOrder(null, EcommerceOrderStatus.Draft);

        order.ApplyPaymentStatus(PaymentStatus.Failed);

        Assert.Equal(PaymentStatus.Failed, order.PaymentStatus);
        Assert.Equal(EcommerceOrderStatus.Failed, order.Status);
    }

    [Fact]
    public void ApplyPaymentStatus_PaidOnPaidOrder_DoesNotThrowAndPaidAtUnchanged()
    {
        var paidAt = new DateTime(2026, 1, 10, 9, 0, 0, DateTimeKind.Utc);
        var order = new EcommerceOrder(
            Guid.NewGuid(),
            StoreId,
            Guid.NewGuid(),
            "order-token",
            "Jane Doe",
            "jane@example.com",
            null,
            FulfillmentMethod.Delivery,
            "123 Main St",
            null,
            "Springfield",
            "IL",
            "62701",
            null,
            100m,
            10m,
            110m,
            new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            EcommerceOrderStatus.Paid,
            PaymentStatus.Paid,
            paidAt);

        order.ApplyPaymentStatus(PaymentStatus.Paid);

        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
        Assert.Equal(paidAt, order.PaidAt);
    }

    [Theory]
    [InlineData(PaymentStatus.Refunded)]
    [InlineData(PaymentStatus.Authorized)]
    [InlineData(PaymentStatus.Cancelled)]
    public void ApplyPaymentStatus_UnsupportedNonPaidStatus_ThrowsAndStateUnchanged(PaymentStatus paymentStatus)
    {
        var order = new EcommerceOrder(null, EcommerceOrderStatus.Draft);

        var ex = Assert.Throws<InvalidStatusException>(() => order.ApplyPaymentStatus(paymentStatus));

        Assert.Equal("Unsupported payment status value.", ex.Message);
        Assert.Equal(EcommerceOrderStatus.Draft, order.Status);
        Assert.Equal(PaymentStatus.Pending, order.PaymentStatus);
    }

    [Fact]
    public void ApplyPaymentStatus_PaidOnDraftOrderWithoutStore_ThrowsAndStateUnchanged()
    {
        var order = new EcommerceOrder(null, EcommerceOrderStatus.Draft);

        var ex = Assert.Throws<DomainValidationException>(() => order.ApplyPaymentStatus(PaymentStatus.Paid));

        Assert.Equal("Order must be associated with a store to be paid.", ex.Message);
        Assert.Equal(EcommerceOrderStatus.Draft, order.Status);
        Assert.Equal(PaymentStatus.Pending, order.PaymentStatus);
        Assert.Null(order.PaidAt);
    }

    [Fact]
    public void ApplyPaymentStatus_PaidOnDraftOrderWithStore_Succeeds()
    {
        var order = new EcommerceOrder(StoreId, EcommerceOrderStatus.Draft);

        order.ApplyPaymentStatus(PaymentStatus.Paid);

        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
        Assert.NotNull(order.PaidAt);
    }

    [Fact]
    public void ApplyPaymentStatus_PaidAfterFailed_Succeeds()
    {
        var order = new EcommerceOrder(StoreId, EcommerceOrderStatus.Failed);

        order.ApplyPaymentStatus(PaymentStatus.Paid);

        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
        Assert.NotNull(order.PaidAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void EcommerceOrderItem_NonPositiveQuantity_Throws(decimal quantity)
    {
        var ex = Assert.Throws<DomainValidationException>(() =>
            new EcommerceOrderItem(Guid.NewGuid(), Guid.NewGuid(), "Milk", "1234567890", 10m, quantity, 0.21m, 10m, 1m, 11m));

        Assert.Equal("Quantity must be greater than zero.", ex.Message);
    }

    [Fact]
    public void EcommerceOrderItem_ValidQuantity_AssignsValues()
    {
        var item = new EcommerceOrderItem(Guid.NewGuid(), Guid.NewGuid(), "Milk", "1234567890", 10m, 2m, 0.21m, 20m, 2m, 22m);

        Assert.Equal(2m, item.Quantity);
        Assert.Equal("Milk", item.ProductName);
    }
}
