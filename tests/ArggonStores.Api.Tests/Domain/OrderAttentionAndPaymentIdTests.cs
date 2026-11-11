using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

// #759: attention-reason precedence and payment-id binding on PaymentTransaction.
public class OrderAttentionAndPaymentIdTests
{
    private static EcommerceOrder NewOrder() => new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "tok", "Jane", "jane@example.com", null,
        FulfillmentMethod.Pickup, null, null, null, null, null, null, 100m, 10m, 110m, DateTime.UtcNow,
        EcommerceOrderStatus.Paid, PaymentStatus.Paid, DateTime.UtcNow);

    [Fact]
    public void Severity_FollowsPmPrecedence()
    {
        OrderAttentionReason[] ordered =
        [
            OrderAttentionReason.ChargedBack, OrderAttentionReason.Refunded, OrderAttentionReason.DoubleCharge,
            OrderAttentionReason.RefundRequired, OrderAttentionReason.InMediation, OrderAttentionReason.PartialRefund,
        ];
        for (var i = 1; i < ordered.Length; i++)
        {
            Assert.True(ordered[i - 1].Severity() > ordered[i].Severity(), $"{ordered[i - 1]} > {ordered[i]}");
        }
        Assert.Equal(0, OrderAttentionReason.None.Severity());
    }

    [Fact]
    public void RaiseAttention_HigherSeverity_Replaces()
    {
        var order = NewOrder();
        var t0 = DateTime.UtcNow;
        Assert.True(order.RaiseAttention(OrderAttentionReason.RefundRequired, t0));
        Assert.True(order.RaiseAttention(OrderAttentionReason.DoubleCharge, t0.AddMinutes(1)));
        Assert.Equal(OrderAttentionReason.DoubleCharge, order.AttentionReason);
        Assert.Equal(t0.AddMinutes(1), order.AttentionRaisedAt);
    }

    [Theory]
    [InlineData(OrderAttentionReason.DoubleCharge)]
    [InlineData(OrderAttentionReason.RefundRequired)]
    [InlineData(OrderAttentionReason.PartialRefund)]
    public void RaiseAttention_LowerOrEqualSeverity_KeepsExisting(OrderAttentionReason lower)
    {
        var order = NewOrder();
        var t0 = DateTime.UtcNow;
        order.RaiseAttention(OrderAttentionReason.DoubleCharge, t0);
        Assert.False(order.RaiseAttention(lower, t0.AddMinutes(1)));
        Assert.Equal(OrderAttentionReason.DoubleCharge, order.AttentionReason);
        Assert.Equal(t0, order.AttentionRaisedAt);
    }

    [Fact]
    public void RaiseAttention_None_Throws()
    {
        Assert.Throws<DomainValidationException>(() => NewOrder().RaiseAttention(OrderAttentionReason.None, DateTime.UtcNow));
    }

    [Fact]
    public void Ctor_RejectsEmptyStoreId()
    {
        Assert.Throws<DomainValidationException>(() =>
            new PaymentTransaction(Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), "MercadoPago", 10m, PaymentStatus.Pending, DateTime.UtcNow));
        Assert.Throws<DomainValidationException>(() =>
            new PaymentTransaction(Guid.NewGuid(), Guid.Empty, "MercadoPago", 10m, PaymentStatus.Pending, DateTime.UtcNow));
    }

    [Fact]
    public void RecordProviderPayment_BindsIdWithoutTouchingPreferenceReference()
    {
        var row = new PaymentTransaction(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow, "pref-123");
        var now = DateTime.UtcNow;

        row.RecordProviderPayment(" 54321 ", PaymentStatus.Paid, "approved", now);

        Assert.Equal("54321", row.ProviderPaymentId);
        Assert.Equal("pref-123", row.ProviderReference);
        Assert.Equal("approved", row.ProviderStatus);
        Assert.Equal(now, row.ProviderStatusAt);
        Assert.Equal(PaymentStatus.Paid, row.Status);
    }

    [Fact]
    public void RecordProviderPayment_SameIdIsIdempotent_DifferentIdThrows()
    {
        var row = new PaymentTransaction(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow, "pref-123");
        row.RecordProviderPayment("1", PaymentStatus.Paid, "approved", DateTime.UtcNow);
        row.RecordProviderPayment("1", PaymentStatus.Paid, "approved", DateTime.UtcNow);
        Assert.Throws<DomainValidationException>(() => row.RecordProviderPayment("2", PaymentStatus.Paid, "approved", DateTime.UtcNow));
        Assert.Equal("1", row.ProviderPaymentId);
    }

    // #749: Paid -> Refunded, idempotent, never from another status or via TransitionTo.
    [Fact]
    public void MarkRefunded_FromPaid_SetsRefunded_ThenIsIdempotent()
    {
        var order = NewOrder();
        Assert.True(order.MarkRefunded(DateTime.UtcNow));
        Assert.Equal(EcommerceOrderStatus.Refunded, order.Status);
        Assert.Equal(PaymentStatus.Refunded, order.PaymentStatus);
        Assert.False(order.MarkRefunded(DateTime.UtcNow));
        Assert.Throws<InvalidStatusException>(() => order.TransitionTo(EcommerceOrderStatus.Cancelled));
    }

    [Fact]
    public void MarkRefunded_FromNonPaid_Throws()
    {
        var order = new EcommerceOrder(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "tok", "Jane", "jane@example.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null, 100m, 10m, 110m, DateTime.UtcNow,
            EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null);
        Assert.Throws<DomainValidationException>(() => order.MarkRefunded(DateTime.UtcNow));
        Assert.Equal(EcommerceOrderStatus.PendingPayment, order.Status);
    }

    [Fact]
    public void RecordRefundedAmount_IsClampedToAmount()
    {
        var row = new PaymentTransaction(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "MercadoPago", 110m, PaymentStatus.Paid, DateTime.UtcNow);
        row.RecordRefundedAmount(500m);
        Assert.Equal(110m, row.RefundedAmount);
        row.RecordRefundedAmount(-1m);
        Assert.Equal(0m, row.RefundedAmount);
    }

    [Fact]
    public void AutoResolveAttention_OnlyResolvesTheExpectedActiveReason()
    {
        var order = NewOrder();
        Assert.False(order.AutoResolveAttention(OrderAttentionReason.RefundRequired, DateTime.UtcNow));
        order.RaiseAttention(OrderAttentionReason.DoubleCharge, DateTime.UtcNow);
        Assert.False(order.AutoResolveAttention(OrderAttentionReason.RefundRequired, DateTime.UtcNow));
        Assert.True(order.NeedsAttention);

        var other = NewOrder();
        other.RaiseAttention(OrderAttentionReason.RefundRequired, DateTime.UtcNow);
        Assert.True(other.AutoResolveAttention(OrderAttentionReason.RefundRequired, DateTime.UtcNow));
        Assert.False(other.NeedsAttention);
        Assert.Null(other.AttentionResolvedBy);
        Assert.False(other.AutoResolveAttention(OrderAttentionReason.RefundRequired, DateTime.UtcNow));
    }
}
