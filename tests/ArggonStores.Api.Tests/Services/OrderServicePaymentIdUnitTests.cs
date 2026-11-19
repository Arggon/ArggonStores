using Microsoft.Extensions.Logging.Abstractions;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Application.Common;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Sales;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace ArggonStores.Tests.Services;

// #759: one PaymentTransaction per MercadoPago payment id; double charges and payments
// after a cancel are kept as rows and flagged on the order, never dropped.
public class OrderServicePaymentIdUnitTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid ProductId = Guid.NewGuid();

    private sealed class Harness
    {
        public Mock<IOrderRepository> Orders { get; } = new();
        public Mock<IUnitOfWork> UnitOfWork { get; } = new();
        public Mock<ISaleService> Sales { get; } = new();
        public Mock<IDbExceptionInspector> Inspector { get; } = new();
        public Mock<IStoreInventoryRepository> Inventory { get; } = new();
        public OrderService Service { get; }

        public Harness(EcommerceOrder order)
        {
            UnitOfWork
                .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
                .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((op, ct) => op(ct));
            Orders.Setup(r => r.GetWithTransactionsAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);
            Orders.Setup(r => r.GetWithItemsAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);
            Orders.Setup(r => r.GetWithItemsAndTransactionsAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);
            Orders.Setup(r => r.LockStatusForUpdateAsync(order.Id, order.StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(() => order.Status);
            Inventory
                .Setup(r => r.TryDeductStockAtomicallyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            Service = new OrderService(
                Orders.Object,
                new Mock<ISaleRepository>().Object,
                Inventory.Object,
                new Mock<IStockMovementRepository>().Object,
                UnitOfWork.Object,
                new Mock<ICartRepository>().Object,
                Sales.Object,
                new Mock<IStockVersionService>().Object,
                new Mock<IOrderChangedPublisher>().Object,
                Inspector.Object,
                new TenantContext(NullLogger<TenantContext>.Instance));
        }
    }

    private static EcommerceOrder BuildOrder(EcommerceOrderStatus status, PaymentStatus paymentStatus)
    {
        var order = new EcommerceOrder(
            Guid.NewGuid(), StoreId, Guid.NewGuid(), "order-token", "Jane Doe", "jane@example.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null, 100m, 10m, 110m, DateTime.UtcNow,
            status, paymentStatus, paymentStatus == PaymentStatus.Paid ? DateTime.UtcNow : null);
        order.Items = [new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Milk", "1", 10m, 2m, 0.21m, 20m, 4.2m, 24.2m)];
        return order;
    }

    private static PaymentTransaction PaidRow(EcommerceOrder order, string paymentId)
    {
        var row = new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow.AddMinutes(-5), "pref-1");
        row.RecordProviderPayment(paymentId, PaymentStatus.Paid, "approved", DateTime.UtcNow.AddMinutes(-4));
        order.PaymentTransactions.Add(row);
        return row;
    }

    [Fact]
    public async Task DoubleCharge_NewPaymentIdOnPaidOrder_AddsRowAndFlags_FirstRowUntouched()
    {
        var order = BuildOrder(EcommerceOrderStatus.Paid, PaymentStatus.Paid);
        var first = PaidRow(order, "111");
        var firstStatusAt = first.ProviderStatusAt;
        var h = new Harness(order);

        var result = await h.Service.UpdatePaymentStatusAsync(order.Id, "222", nameof(PaymentStatus.Paid), "approved");

        Assert.Equal("Paid", result.Status);
        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(OrderAttentionReason.DoubleCharge, order.AttentionReason);
        Assert.Equal(2, order.PaymentTransactions.Count);
        Assert.Equal("111", first.ProviderPaymentId);
        Assert.Equal(firstStatusAt, first.ProviderStatusAt);
        Assert.Equal("pref-1", first.ProviderReference);
        var second = Assert.Single(order.PaymentTransactions, t => t.ProviderPaymentId == "222");
        Assert.Equal(PaymentStatus.Paid, second.Status);
        h.Orders.Verify(r => r.AddPaymentTransaction(It.Is<PaymentTransaction>(t => t.ProviderPaymentId == "222")), Times.Once);
        h.Orders.Verify(r => r.LockStatusForUpdateAsync(order.Id, order.StoreId, It.IsAny<CancellationToken>()), Times.Once);
        h.Sales.Verify(s => s.CreateSaleFromOrderAsync(It.IsAny<EcommerceOrder>(), It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ManualMarkPaid_ThenMpApproval_BindsPreferenceRow_NoDoubleCharge()
    {
        // Security P3-4: Mark-as-Paid leaves the preference row Paid without a payment id.
        var order = BuildOrder(EcommerceOrderStatus.Paid, PaymentStatus.Paid);
        var preference = new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Paid, DateTime.UtcNow.AddMinutes(-5), "pref-1", null, DateTime.UtcNow.AddMinutes(-5));
        order.PaymentTransactions.Add(preference);
        var h = new Harness(order);

        await h.Service.UpdatePaymentStatusAsync(order.Id, "111", nameof(PaymentStatus.Paid), "approved");

        Assert.Single(order.PaymentTransactions);
        Assert.Equal("111", preference.ProviderPaymentId);
        Assert.Equal(OrderAttentionReason.None, order.AttentionReason);
        h.Orders.Verify(r => r.AddPaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Never);
    }

    [Fact]
    public async Task LegacyNumericReferencePaid_ThenNewPaymentId_IsDoubleCharge()
    {
        // A pre-#759 row whose ProviderReference holds the MP payment id counts as a provider payment.
        var order = BuildOrder(EcommerceOrderStatus.Paid, PaymentStatus.Paid);
        order.PaymentTransactions.Add(new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Paid, DateTime.UtcNow.AddMinutes(-5), "1000", null, DateTime.UtcNow.AddMinutes(-5)));
        var h = new Harness(order);

        await h.Service.UpdatePaymentStatusAsync(order.Id, "2000", nameof(PaymentStatus.Paid), "approved");

        Assert.Equal(2, order.PaymentTransactions.Count);
        Assert.Equal(OrderAttentionReason.DoubleCharge, order.AttentionReason);
    }

    [Fact]
    public async Task Replay_SamePaymentIdOnPaidOrder_IsNoOp()
    {
        var order = BuildOrder(EcommerceOrderStatus.Paid, PaymentStatus.Paid);
        PaidRow(order, "111");
        var h = new Harness(order);

        await h.Service.UpdatePaymentStatusAsync(order.Id, "111", nameof(PaymentStatus.Paid), "approved");

        Assert.Single(order.PaymentTransactions);
        Assert.Equal(OrderAttentionReason.None, order.AttentionReason);
        h.Orders.Verify(r => r.AddPaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Never);
    }

    [Fact]
    public async Task DoubleCharge_DoesNotDowngradeChargedBack()
    {
        var order = BuildOrder(EcommerceOrderStatus.Paid, PaymentStatus.Paid);
        PaidRow(order, "111");
        order.RaiseAttention(OrderAttentionReason.ChargedBack, DateTime.UtcNow.AddMinutes(-1));
        var h = new Harness(order);

        await h.Service.UpdatePaymentStatusAsync(order.Id, "222", nameof(PaymentStatus.Paid), "approved");

        Assert.Equal(OrderAttentionReason.ChargedBack, order.AttentionReason);
        Assert.Equal(2, order.PaymentTransactions.Count);
    }

    [Fact]
    public async Task TwoPaymentsAfterCancel_KeepsBothRowsAndFlagsRefundRequired()
    {
        var order = BuildOrder(EcommerceOrderStatus.Cancelled, PaymentStatus.Cancelled);
        order.PaymentTransactions.Add(new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow, "pref-1"));
        var h = new Harness(order);

        await Assert.ThrowsAsync<PaymentAfterCancellationException>(
            () => h.Service.UpdatePaymentStatusAsync(order.Id, "111", nameof(PaymentStatus.Paid), "approved"));
        await Assert.ThrowsAsync<PaymentAfterCancellationException>(
            () => h.Service.UpdatePaymentStatusAsync(order.Id, "222", nameof(PaymentStatus.Paid), "approved"));

        Assert.Equal(EcommerceOrderStatus.Cancelled, order.Status);
        Assert.Equal(OrderAttentionReason.RefundRequired, order.AttentionReason);
        Assert.Equal(2, order.PaymentTransactions.Count);
        Assert.Contains(order.PaymentTransactions, t => t.ProviderPaymentId == "111" && t.ProviderReference == "pref-1");
        Assert.Contains(order.PaymentTransactions, t => t.ProviderPaymentId == "222");
        h.Sales.Verify(s => s.CreateSaleFromOrderAsync(It.IsAny<EcommerceOrder>(), It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PaymentIdUniqueViolation_MapsToDuplicateProviderPayment_NotRetried()
    {
        var order = BuildOrder(EcommerceOrderStatus.Paid, PaymentStatus.Paid);
        PaidRow(order, "111");
        var h = new Harness(order);
        var violation = new DbUpdateException("unique");
        h.UnitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(violation);
        h.Inspector.Setup(i => i.IsUniqueViolationOn(violation, PaymentTransaction.ProviderPaymentIdUniqueIndexName)).Returns(true);

        await Assert.ThrowsAsync<DuplicateProviderPaymentException>(
            () => h.Service.UpdatePaymentStatusAsync(order.Id, "222", nameof(PaymentStatus.Paid), "approved"));

        h.UnitOfWork.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── #885 (QA): a "Pagar ahora" retry never leaves a row without a reference ──

    private static ArggonStores.Application.Payments.PaymentService RetryPaymentService(EcommerceOrder order, out Mock<IPaymentTransactionRepository> rows)
    {
        rows = new Mock<IPaymentTransactionRepository>();
        rows.Setup(r => r.ListByOrderIdAsync(order.Id, order.StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => order.PaymentTransactions.OrderBy(t => t.CreatedAt).ToList());
        rows.Setup(r => r.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentTransaction, CancellationToken>((t, _) => order.PaymentTransactions.Add(t))
            .Returns(Task.CompletedTask);
        var gateway = new Mock<ArggonStores.Application.Payments.IMercadoPagoGateway>();
        gateway
            .Setup(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.IsAny<ArggonStores.Application.Payments.MercadoPagoPreferenceRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ArggonStores.Application.Payments.MercadoPagoPreferenceResult { InitPoint = "https://www.mercadopago.com.ar/checkout/v1/redirect?pref_id=pref-2", PreferenceId = "pref-2" });
        return new ArggonStores.Application.Payments.PaymentService(rows.Object, new Mock<IUserRepository>().Object, new Mock<IUnitOfWork>().Object, gateway.Object);
    }

    [Fact]
    public async Task PendingRetry_ThenApproval_LeavesExactlyOneRowWithReference()
    {
        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        var preference = new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow.AddMinutes(-5), "pref-1");
        order.PaymentTransactions.Add(preference);
        var payments = RetryPaymentService(order, out var rows);
        var h = new Harness(order);

        await payments.CreatePaymentPreferenceAsync(order.Id, order, "mi-tienda");
        await h.Service.UpdatePaymentStatusAsync(order.Id, "111", nameof(PaymentStatus.Paid), "approved");

        var row = Assert.Single(order.PaymentTransactions);
        Assert.Same(preference, row);
        Assert.Equal("pref-2", row.ProviderReference);
        Assert.Equal("111", row.ProviderPaymentId);
        Assert.Equal(PaymentStatus.Paid, row.Status);
        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        rows.Verify(r => r.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
        h.Orders.Verify(r => r.AddPaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Never);
    }

    [Fact]
    public async Task RejectedThenRetry_Approval_BindsRetryRow_NoRowWithoutReference()
    {
        var order = BuildOrder(EcommerceOrderStatus.Failed, PaymentStatus.Failed);
        var rejected = new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow.AddMinutes(-10), "pref-1");
        rejected.RecordProviderPayment("100", PaymentStatus.Failed, "rejected", DateTime.UtcNow.AddMinutes(-9));
        order.PaymentTransactions.Add(rejected);
        var payments = RetryPaymentService(order, out _);
        var h = new Harness(order);

        await payments.CreateAccountPaymentPreferenceAsync(order.Id, order);
        await h.Service.UpdatePaymentStatusAsync(order.Id, "200", nameof(PaymentStatus.Paid), "approved");

        Assert.Equal(2, order.PaymentTransactions.Count);
        Assert.All(order.PaymentTransactions, t => Assert.False(string.IsNullOrEmpty(t.ProviderReference)));
        Assert.Equal("pref-1", rejected.ProviderReference);
        var approved = Assert.Single(order.PaymentTransactions, t => t.ProviderPaymentId == "200");
        Assert.Equal("pref-2", approved.ProviderReference);
        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(OrderAttentionReason.None, order.AttentionReason);
        // The approval bound the retry's row; it never inserted one of its own.
        h.Orders.Verify(r => r.AddPaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Never);
    }

    [Fact]
    public async Task Retry_WhileMpReviewsCardPayment_IsRefused()
    {
        const string providerStatus = "in_process";
        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        var row = new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow.AddMinutes(-5), "pref-1");
        row.RecordProviderPayment("111", PaymentStatus.Pending, providerStatus, DateTime.UtcNow.AddMinutes(-4));
        order.PaymentTransactions.Add(row);
        var payments = RetryPaymentService(order, out _);

        Assert.True(await payments.HasPaymentInReviewAsync(order.Id, order.StoreId));
        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => payments.CreatePaymentPreferenceAsync(order.Id, order, "mi-tienda"));
        Assert.Equal(ArggonStores.Application.Payments.PaymentRetryPolicy.InReviewMessage, ex.Message);
        Assert.Equal("pref-1", row.ProviderReference);
    }

    // Agent Lead (#907 low 1): a pending offline ticket (Rapipago / Pago Fácil) does not
    // block paying another way; the retry opens its own row and the ticket row is untouched.
    [Fact]
    public async Task Retry_WithPendingOfflineTicket_IsAllowed()
    {
        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        var ticket = new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow.AddMinutes(-5), "pref-1");
        ticket.RecordProviderPayment("111", PaymentStatus.Pending, "pending", DateTime.UtcNow.AddMinutes(-4));
        order.PaymentTransactions.Add(ticket);
        var payments = RetryPaymentService(order, out _);

        Assert.False(await payments.HasPaymentInReviewAsync(order.Id, order.StoreId));
        var (initPoint, _) = await payments.CreatePaymentPreferenceAsync(order.Id, order, "mi-tienda");

        Assert.Contains("pref-2", initPoint);
        Assert.Equal("pref-1", ticket.ProviderReference);
        Assert.Equal(2, order.PaymentTransactions.Count);
        Assert.Single(order.PaymentTransactions, t => t.ProviderPaymentId is null && t.ProviderReference == "pref-2");
    }

    [Fact]
    public async Task HasPaymentInReview_FalseForUnboundOrSettledRows()
    {
        var order = BuildOrder(EcommerceOrderStatus.Failed, PaymentStatus.Failed);
        order.PaymentTransactions.Add(new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow.AddMinutes(-5), "pref-1"));
        var rejected = new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow.AddMinutes(-4), "pref-0");
        rejected.RecordProviderPayment("100", PaymentStatus.Failed, "rejected", DateTime.UtcNow.AddMinutes(-3));
        order.PaymentTransactions.Add(rejected);
        var payments = RetryPaymentService(order, out _);

        Assert.False(await payments.HasPaymentInReviewAsync(order.Id, order.StoreId));
    }

    [Fact]
    public async Task WebhookAndReconcile_SamePaymentId_Race_CreatesExactlyOneSale()
    {
        // #748b Reviewer M1 / design §10.3: webhook + reconcile on the same payment id
        // serialize on LockStatusForUpdateAsync; exactly one Sale.
        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        order.PaymentTransactions.Add(new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow, "pref-1"));
        var h = new Harness(order);

        // Serialize transaction delegates like a row lock so the second caller observes Paid.
        var txnLock = new object();
        h.UnitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((op, ct) =>
            {
                lock (txnLock)
                {
                    return op(ct);
                }
            });

        var webhook = h.Service.UpdatePaymentStatusAsync(order.Id, "111", nameof(PaymentStatus.Paid), "approved");
        var reconcile = h.Service.UpdatePaymentStatusAsync(order.Id, "111", nameof(PaymentStatus.Paid), "approved");
        await Task.WhenAll(webhook, reconcile);

        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(OrderAttentionReason.None, order.AttentionReason);
        h.Sales.Verify(
            s => s.CreateSaleFromOrderAsync(It.IsAny<EcommerceOrder>(), It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task TwoApprovedPaymentIds_FirstPays_SecondRaisesDoubleCharge_OneSale()
    {
        // Security P2 / Reviewer M2: pay-A pays; pay-B reaches #759 DoubleCharge; one Sale.
        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending);
        order.PaymentTransactions.Add(new PaymentTransaction(Guid.NewGuid(), order.StoreId, order.Id, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow, "pref-1"));
        var h = new Harness(order);

        await h.Service.UpdatePaymentStatusAsync(order.Id, "111", nameof(PaymentStatus.Paid), "approved");
        await h.Service.UpdatePaymentStatusAsync(order.Id, "222", nameof(PaymentStatus.Paid), "approved");

        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(OrderAttentionReason.DoubleCharge, order.AttentionReason);
        Assert.Equal(2, order.PaymentTransactions.Count);
        Assert.Contains(order.PaymentTransactions, t => t.ProviderPaymentId == "111");
        Assert.Contains(order.PaymentTransactions, t => t.ProviderPaymentId == "222");
        h.Sales.Verify(
            s => s.CreateSaleFromOrderAsync(It.IsAny<EcommerceOrder>(), It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

}
