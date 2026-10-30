using ArggonStores.Application.Orders;
using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Products;
using Microsoft.Extensions.Logging.Abstractions;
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
        Mock<IMercadoPagoPaymentReader> reader) =>
        new(
            orders.Object,
            orderService.Object,
            reader.Object,
            Verifier(),
            NullLogger<MercadoPagoOrderReconciler>.Instance);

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
}
