using ArggonStores.Application.Orders;
using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Services;

public class MercadoPagoOrderReconcilerUnitTests
{
    private static readonly Guid StoreId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid OrderId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid CartId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private const string PaymentId = "123456789";
    private const string CollectorId = "777000111";
    private const string Currency = "ARS";
    private const decimal Total = 110m;

    private static ReconcileOptions Opts(bool dryRun = false, int budget = 20) => new()
    {
        Enabled = true,
        DryRun = dryRun,
        PendingMinAgeMinutes = 30,
        MaxPendingAgeDays = 14,
        PageSize = 50,
        PerStoreHttpBudget = budget,
    };

    private static MercadoPagoPaymentVerifier Verifier() =>
        new(
            Mock.Of<IStoreMercadoPagoResolver>(r =>
                r.ResolveAsync(StoreId, It.IsAny<CancellationToken>()) == Task.FromResult<StoreMercadoPagoCredentials?>(
                    new StoreMercadoPagoCredentials
                    {
                        AccessToken = "tok",
                        CollectorId = CollectorId,
                        UserId = "u1"
                    })),
            Options.Create(new PosSettings { CurrencyCode = Currency }));

    private static EcommerceOrder PendingCardOrder(PaymentMethod method = PaymentMethod.Card) =>
        new(
            OrderId,
            StoreId,
            CartId,
            "order-token",
            "Jane Doe",
            "jane@example.com",
            null,
            FulfillmentMethod.Pickup,
            null, null, null, null, null, null,
            100m, 10m, Total,
            DateTime.UtcNow.AddHours(-2),
            EcommerceOrderStatus.PendingPayment,
            PaymentStatus.Pending,
            null,
            paymentMethod: method);

    private static MercadoPagoPaymentDetails ApprovedPayment(decimal? amount = Total, string? collector = CollectorId) =>
        new()
        {
            Id = PaymentId,
            Status = "approved",
            ExternalReference = OrderId.ToString("D"),
            TransactionAmount = amount,
            CurrencyId = Currency,
            CollectorId = collector
        };

    private static MercadoPagoOrderReconciler Create(
        Mock<IOrderRepository> orders,
        Mock<IOrderService> orderService,
        Mock<IMercadoPagoPaymentReader> reader,
        Microsoft.Extensions.Logging.ILogger<MercadoPagoOrderReconciler>? logger = null) =>
        new(
            orders.Object,
            orderService.Object,
            reader.Object,
            Verifier(),
            logger ?? NullLogger<MercadoPagoOrderReconciler>.Instance);

    private static EcommerceOrderDto PaidDto() => new()
    {
        Id = OrderId,
        Status = EcommerceOrderStatus.Paid.ToString(),
        Total = Total
    };

    [Fact]
    public async Task HappyPath_ApprovedPayment_CallsUpdatePaymentStatus_Once()
    {
        var orders = new Mock<IOrderRepository>();
        orders.Setup(r => r.ListPendingCardOrderIdsForReconcileAsync(
                StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Guid> { OrderId });

        var orderService = new Mock<IOrderService>();
        orderService.Setup(s => s.GetOrderEntityByIdAsync(OrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PendingCardOrder());
        orderService.Setup(s => s.UpdatePaymentStatusAsync(
                OrderId, PaymentId, "Paid", "approved", It.IsAny<CancellationToken>()))
            .ReturnsAsync(PaidDto());

        var reader = new Mock<IMercadoPagoPaymentReader>();
        reader.Setup(r => r.SearchByExternalReferenceAsync(StoreId, OrderId, 0, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoPaymentSearchPage
            {
                Results = [ApprovedPayment()],
                Total = 1,
                Offset = 0,
                Limit = 50
            });
        reader.Setup(r => r.GetPaymentAsync(StoreId, PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApprovedPayment());

        var result = await Create(orders, orderService, reader)
            .ReconcileStoreAsync(StoreId, Opts(), "corr", CancellationToken.None);

        Assert.Equal(1, result.OrdersScanned);
        Assert.Equal(1, result.Paid);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(
            OrderId, PaymentId, "Paid", "approved", It.IsAny<CancellationToken>()), Times.Once);
        reader.Verify(r => r.SearchByExternalReferenceAsync(StoreId, OrderId, 0, 50, It.IsAny<CancellationToken>()), Times.Once);
        reader.Verify(r => r.GetPaymentAsync(StoreId, PaymentId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task VerificationReject_BadAmount_LeavesOrderUntouched()
    {
        var orders = new Mock<IOrderRepository>();
        orders.Setup(r => r.ListPendingCardOrderIdsForReconcileAsync(
                StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Guid> { OrderId });

        var orderService = new Mock<IOrderService>();
        orderService.Setup(s => s.GetOrderEntityByIdAsync(OrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PendingCardOrder());

        var reader = new Mock<IMercadoPagoPaymentReader>();
        var bad = ApprovedPayment(amount: 1m);
        reader.Setup(r => r.SearchByExternalReferenceAsync(StoreId, OrderId, 0, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoPaymentSearchPage { Results = [bad], Total = 1, Limit = 50 });
        reader.Setup(r => r.GetPaymentAsync(StoreId, PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(bad);

        var result = await Create(orders, orderService, reader)
            .ReconcileStoreAsync(StoreId, Opts(), "corr", CancellationToken.None);

        Assert.Equal(1, result.VerificationRejected);
        Assert.Equal(0, result.Paid);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(
            It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DryRun_PerformsZeroPayCalls()
    {
        var orders = new Mock<IOrderRepository>();
        orders.Setup(r => r.ListPendingCardOrderIdsForReconcileAsync(
                StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Guid> { OrderId });

        var orderService = new Mock<IOrderService>();
        orderService.Setup(s => s.GetOrderEntityByIdAsync(OrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PendingCardOrder());

        var reader = new Mock<IMercadoPagoPaymentReader>();
        reader.Setup(r => r.SearchByExternalReferenceAsync(StoreId, OrderId, 0, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoPaymentSearchPage
            {
                Results = [ApprovedPayment()],
                Total = 1,
                Limit = 50
            });
        reader.Setup(r => r.GetPaymentAsync(StoreId, PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApprovedPayment());

        var result = await Create(orders, orderService, reader)
            .ReconcileStoreAsync(StoreId, Opts(dryRun: true), "corr", CancellationToken.None);

        Assert.Equal(0, result.Paid);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(
            It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CancelledOrder_ApprovedMp_DoesNotForcePaid()
    {
        var orders = new Mock<IOrderRepository>();
        orders.Setup(r => r.ListPendingCardOrderIdsForReconcileAsync(
                StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Guid> { OrderId });

        var orderService = new Mock<IOrderService>();
        orderService.Setup(s => s.GetOrderEntityByIdAsync(OrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PendingCardOrder());
        orderService.Setup(s => s.UpdatePaymentStatusAsync(
                OrderId, PaymentId, "Paid", "approved", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new PaymentAfterCancellationException(OrderId, PaymentId));

        var reader = new Mock<IMercadoPagoPaymentReader>();
        reader.Setup(r => r.SearchByExternalReferenceAsync(StoreId, OrderId, 0, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoPaymentSearchPage
            {
                Results = [ApprovedPayment()],
                Total = 1,
                Limit = 50
            });
        reader.Setup(r => r.GetPaymentAsync(StoreId, PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApprovedPayment());

        var result = await Create(orders, orderService, reader)
            .ReconcileStoreAsync(StoreId, Opts(), "corr", CancellationToken.None);

        Assert.Equal(0, result.Paid);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(
            OrderId, PaymentId, "Paid", "approved", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CandidateQuery_UsesTakeEqualToHttpBudget()
    {
        var orders = new Mock<IOrderRepository>();
        orders.Setup(r => r.ListPendingCardOrderIdsForReconcileAsync(
                StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), 7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<Guid>())
            .Verifiable();

        await Create(orders, new Mock<IOrderService>(), new Mock<IMercadoPagoPaymentReader>())
            .ReconcileStoreAsync(StoreId, Opts(budget: 7), "corr", CancellationToken.None);

        orders.Verify();
    }

    [Fact]
    public void SharedVerifier_InjectedIntoWebhookAndReconcile()
    {
        Assert.Contains(
            typeof(WebhookEventProcessor).GetConstructors()[0].GetParameters(),
            p => p.ParameterType == typeof(IMercadoPagoPaymentVerifier));
        Assert.Contains(
            typeof(MercadoPagoOrderReconciler).GetConstructors()[0].GetParameters(),
            p => p.ParameterType == typeof(IMercadoPagoPaymentVerifier));
    }

    [Fact]
    public async Task HttpBudget_StopsBeforeSecondOrder_WhenBudgetIsOne()
    {
        var order2 = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
        var orders = new Mock<IOrderRepository>();
        orders.Setup(r => r.ListPendingCardOrderIdsForReconcileAsync(
                StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Guid> { OrderId, order2 });

        var orderService = new Mock<IOrderService>();
        orderService.Setup(s => s.GetOrderEntityByIdAsync(OrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PendingCardOrder());
        orderService.Setup(s => s.UpdatePaymentStatusAsync(
                OrderId, PaymentId, "Paid", "approved", It.IsAny<CancellationToken>()))
            .ReturnsAsync(PaidDto());

        var reader = new Mock<IMercadoPagoPaymentReader>();
        // budget=1: one search consumes it; GET cannot run → no pay; second order skipped_budget
        reader.Setup(r => r.SearchByExternalReferenceAsync(StoreId, OrderId, 0, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoPaymentSearchPage
            {
                Results = [ApprovedPayment()],
                Total = 1,
                Limit = 50
            });

        var result = await Create(orders, orderService, reader)
            .ReconcileStoreAsync(StoreId, Opts(budget: 1), "corr", CancellationToken.None);

        Assert.Equal(0, result.Paid);
        reader.Verify(r => r.GetPaymentAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(
            It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static MercadoPagoPaymentDetails ApprovedPaymentWithId(string paymentId, decimal? amount = Total, string? collector = CollectorId) =>
        new()
        {
            Id = paymentId,
            Status = "approved",
            ExternalReference = OrderId.ToString("D"),
            TransactionAmount = amount,
            CurrencyId = Currency,
            CollectorId = collector
        };

    [Fact]
    public async Task TwoApprovedHits_FirstPays_SecondStillCallsUpdatePaymentStatus_ForDoubleCharge()
    {
        // Security P2 / Reviewer M2: every approved id reaches UpdatePaymentStatusAsync (#759).
        const string payA = "111";
        const string payB = "222";
        var orders = new Mock<IOrderRepository>();
        orders.Setup(r => r.ListPendingCardOrderIdsForReconcileAsync(
                StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Guid> { OrderId });

        var orderService = new Mock<IOrderService>();
        orderService.Setup(s => s.GetOrderEntityByIdAsync(OrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PendingCardOrder());
        orderService.Setup(s => s.UpdatePaymentStatusAsync(
                OrderId, It.IsAny<string?>(), "Paid", "approved", It.IsAny<CancellationToken>()))
            .ReturnsAsync(PaidDto());

        var reader = new Mock<IMercadoPagoPaymentReader>();
        reader.Setup(r => r.SearchByExternalReferenceAsync(StoreId, OrderId, 0, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoPaymentSearchPage
            {
                Results = [ApprovedPaymentWithId(payA), ApprovedPaymentWithId(payB)],
                Total = 2,
                Limit = 50
            });
        reader.Setup(r => r.GetPaymentAsync(StoreId, payA, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApprovedPaymentWithId(payA));
        reader.Setup(r => r.GetPaymentAsync(StoreId, payB, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApprovedPaymentWithId(payB));

        var result = await Create(orders, orderService, reader)
            .ReconcileStoreAsync(StoreId, Opts(), "corr", CancellationToken.None);

        Assert.Equal(1, result.Paid);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(
            OrderId, payA, "Paid", "approved", It.IsAny<CancellationToken>()), Times.Once);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(
            OrderId, payB, "Paid", "approved", It.IsAny<CancellationToken>()), Times.Once);
    }

    private static EcommerceOrderDto PaidDtoWithAttention(string? attentionReason) => new()
    {
        Id = OrderId,
        Status = EcommerceOrderStatus.Paid.ToString(),
        Total = Total,
        AttentionReason = attentionReason
    };

    private static EcommerceOrder PaidCardOrder() =>
        new(
            OrderId,
            StoreId,
            CartId,
            "order-token",
            "Jane Doe",
            "jane@example.com",
            null,
            FulfillmentMethod.Pickup,
            null, null, null, null, null, null,
            100m, 10m, Total,
            DateTime.UtcNow.AddHours(-2),
            EcommerceOrderStatus.Paid,
            PaymentStatus.Paid,
            null,
            paymentMethod: PaymentMethod.Card);

    [Fact]
    public async Task TwoApprovedHits_SecondLogsDoubleCharge_NotPaid()
    {
        // #1086 L3: second approved id must log double_charge, never "paid".
        const string payA = "111";
        const string payB = "222";
        var orders = new Mock<IOrderRepository>();
        orders.Setup(r => r.ListPendingCardOrderIdsForReconcileAsync(
                StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Guid> { OrderId });

        var orderService = new Mock<IOrderService>();
        var getCalls = 0;
        orderService.Setup(s => s.GetOrderEntityByIdAsync(OrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                getCalls++;
                // First hit still Pending; after pay-A the order is Paid for pay-B verification.
                return getCalls == 1 ? PendingCardOrder() : PaidCardOrder();
            });
        orderService.Setup(s => s.UpdatePaymentStatusAsync(
                OrderId, payA, "Paid", "approved", It.IsAny<CancellationToken>()))
            .ReturnsAsync(PaidDto());
        orderService.Setup(s => s.UpdatePaymentStatusAsync(
                OrderId, payB, "Paid", "approved", It.IsAny<CancellationToken>()))
            .ReturnsAsync(PaidDtoWithAttention(nameof(OrderAttentionReason.DoubleCharge)));

        var reader = new Mock<IMercadoPagoPaymentReader>();
        reader.Setup(r => r.SearchByExternalReferenceAsync(StoreId, OrderId, 0, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoPaymentSearchPage
            {
                Results = [ApprovedPaymentWithId(payA), ApprovedPaymentWithId(payB)],
                Total = 2,
                Limit = 50
            });
        reader.Setup(r => r.GetPaymentAsync(StoreId, payA, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApprovedPaymentWithId(payA));
        reader.Setup(r => r.GetPaymentAsync(StoreId, payB, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApprovedPaymentWithId(payB));

        var logger = new CapturingLogger<MercadoPagoOrderReconciler>();
        var result = await Create(orders, orderService, reader, logger)
            .ReconcileStoreAsync(StoreId, Opts(), "corr", CancellationToken.None);

        Assert.Equal(1, result.Paid);
        Assert.Contains(logger.Entries, e => e.Message.Contains($": paid", StringComparison.Ordinal)
            && e.Message.Contains(payA, StringComparison.Ordinal));
        Assert.Contains(logger.Entries, e => e.Message.Contains(": double_charge", StringComparison.Ordinal)
            && e.Message.Contains(payB, StringComparison.Ordinal));
        Assert.DoesNotContain(logger.Entries, e => e.Message.Contains(payB, StringComparison.Ordinal)
            && e.Message.Contains(": paid", StringComparison.Ordinal)
            && !e.Message.Contains("double_charge", StringComparison.Ordinal)
            && !e.Message.Contains("noop_already_paid", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AlreadyPaidSamePaymentId_LogsNoopAlreadyPaid()
    {
        // #1086 L3: replay of the same id on an already-Paid order is noop_already_paid.
        var orders = new Mock<IOrderRepository>();
        orders.Setup(r => r.ListPendingCardOrderIdsForReconcileAsync(
                StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Guid> { OrderId });

        var orderService = new Mock<IOrderService>();
        orderService.Setup(s => s.GetOrderEntityByIdAsync(OrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PaidCardOrder());
        orderService.Setup(s => s.UpdatePaymentStatusAsync(
                OrderId, PaymentId, "Paid", "approved", It.IsAny<CancellationToken>()))
            .ReturnsAsync(PaidDtoWithAttention(nameof(OrderAttentionReason.None)));

        var reader = new Mock<IMercadoPagoPaymentReader>();
        reader.Setup(r => r.SearchByExternalReferenceAsync(StoreId, OrderId, 0, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoPaymentSearchPage
            {
                Results = [ApprovedPayment()],
                Total = 1,
                Limit = 50
            });
        reader.Setup(r => r.GetPaymentAsync(StoreId, PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApprovedPayment());

        var logger = new CapturingLogger<MercadoPagoOrderReconciler>();
        await Create(orders, orderService, reader, logger)
            .ReconcileStoreAsync(StoreId, Opts(), "corr", CancellationToken.None);

        Assert.Contains(logger.Entries, e => e.Message.Contains(": noop_already_paid", StringComparison.Ordinal));
        Assert.DoesNotContain(logger.Entries, e => e.Message.Contains(": paid", StringComparison.Ordinal)
            && !e.Message.Contains("noop_already_paid", StringComparison.Ordinal)
            && !e.Message.Contains("double_charge", StringComparison.Ordinal)
            && !e.Message.Contains("paid_after_cancel", StringComparison.Ordinal));
    }

    [Fact]
    public async Task VerificationReject_FirstBadAmount_TriesSecondApprovedHit()
    {
        const string badId = "111";
        const string goodId = "222";
        var orders = new Mock<IOrderRepository>();
        orders.Setup(r => r.ListPendingCardOrderIdsForReconcileAsync(
                StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Guid> { OrderId });

        var orderService = new Mock<IOrderService>();
        orderService.Setup(s => s.GetOrderEntityByIdAsync(OrderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PendingCardOrder());
        orderService.Setup(s => s.UpdatePaymentStatusAsync(
                OrderId, goodId, "Paid", "approved", It.IsAny<CancellationToken>()))
            .ReturnsAsync(PaidDto());

        var reader = new Mock<IMercadoPagoPaymentReader>();
        reader.Setup(r => r.SearchByExternalReferenceAsync(StoreId, OrderId, 0, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoPaymentSearchPage
            {
                Results = [ApprovedPaymentWithId(badId, amount: 1m), ApprovedPaymentWithId(goodId)],
                Total = 2,
                Limit = 50
            });
        reader.Setup(r => r.GetPaymentAsync(StoreId, badId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApprovedPaymentWithId(badId, amount: 1m));
        reader.Setup(r => r.GetPaymentAsync(StoreId, goodId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ApprovedPaymentWithId(goodId));

        var result = await Create(orders, orderService, reader)
            .ReconcileStoreAsync(StoreId, Opts(), "corr", CancellationToken.None);

        Assert.Equal(1, result.Paid);
        Assert.Equal(0, result.VerificationRejected);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(
            OrderId, goodId, "Paid", "approved", It.IsAny<CancellationToken>()), Times.Once);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(
            OrderId, badId, It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RateLimited_UsesRetryAfter_AndSkipsStoreAfterThreeHardFailures()
    {
        var order2 = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
        var order3 = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
        var order4 = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        var orders = new Mock<IOrderRepository>();
        orders.Setup(r => r.ListPendingCardOrderIdsForReconcileAsync(
                StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Guid> { OrderId, order2, order3, order4 });

        var reader = new Mock<IMercadoPagoPaymentReader>();
        reader.Setup(r => r.SearchByExternalReferenceAsync(
                StoreId, It.IsAny<Guid>(), 0, 50, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MercadoPagoRateLimitedException("limited", TimeSpan.FromSeconds(2), 429));

        var fake = new FakeTimeProvider();
        fake.SetUtcNow(DateTimeOffset.Parse("2026-10-30T12:00:00Z"));

        var reconciler = new MercadoPagoOrderReconciler(
            orders.Object,
            new Mock<IOrderService>().Object,
            reader.Object,
            Verifier(),
            NullLogger<MercadoPagoOrderReconciler>.Instance,
            fake);

        // FakeTimeProvider does not auto-fire Task.Delay timers; pump the clock.
        using var pumpCts = new CancellationTokenSource();
        var pump = Task.Run(async () =>
        {
            while (!pumpCts.IsCancellationRequested)
            {
                fake.Advance(TimeSpan.FromSeconds(5));
                try { await Task.Delay(5, pumpCts.Token); }
                catch (OperationCanceledException) { break; }
            }
        });

        MercadoPagoOrderReconcileStoreResult result;
        try
        {
            result = await reconciler.ReconcileStoreAsync(StoreId, Opts(), "corr", CancellationToken.None);
        }
        finally
        {
            pumpCts.Cancel();
            try { await pump; } catch (OperationCanceledException) { }
        }

        Assert.True(result.StoreSkippedAfterFailures);
        Assert.Equal(3, result.MpErrors);
        Assert.Equal(0, result.Paid);
        // Fourth order never searched after store skip.
        reader.Verify(r => r.SearchByExternalReferenceAsync(
            StoreId, order4, 0, 50, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ServerError5xx_CountsAsHardFailure_AndSkipsStoreAfterThree()
    {
        var order2 = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
        var order3 = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
        var order4 = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        var orders = new Mock<IOrderRepository>();
        orders.Setup(r => r.ListPendingCardOrderIdsForReconcileAsync(
                StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Guid> { OrderId, order2, order3, order4 });

        var reader = new Mock<IMercadoPagoPaymentReader>();
        reader.Setup(r => r.SearchByExternalReferenceAsync(
                StoreId, It.IsAny<Guid>(), 0, 50, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MercadoPagoServerException("boom", 503));

        var fake = new FakeTimeProvider();
        fake.SetUtcNow(DateTimeOffset.Parse("2026-10-30T12:00:00Z"));
        var reconciler = new MercadoPagoOrderReconciler(
            orders.Object,
            new Mock<IOrderService>().Object,
            reader.Object,
            Verifier(),
            NullLogger<MercadoPagoOrderReconciler>.Instance,
            fake);

        using var pumpCts = new CancellationTokenSource();
        var pump = Task.Run(async () =>
        {
            while (!pumpCts.IsCancellationRequested)
            {
                fake.Advance(TimeSpan.FromSeconds(5));
                try { await Task.Delay(5, pumpCts.Token); }
                catch (OperationCanceledException) { break; }
            }
        });

        MercadoPagoOrderReconcileStoreResult result;
        try
        {
            result = await reconciler.ReconcileStoreAsync(StoreId, Opts(), "corr", CancellationToken.None);
        }
        finally
        {
            pumpCts.Cancel();
            try { await pump; } catch (OperationCanceledException) { }
        }

        Assert.True(result.StoreSkippedAfterFailures);
        Assert.Equal(3, result.MpErrors);
        reader.Verify(r => r.SearchByExternalReferenceAsync(
            StoreId, order4, 0, 50, It.IsAny<CancellationToken>()), Times.Never);
    }

}
