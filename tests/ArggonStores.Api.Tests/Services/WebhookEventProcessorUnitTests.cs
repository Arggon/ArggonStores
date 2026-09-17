using ArggonStores.Application.Orders;
using ArggonStores.Application.Payments;
using ArggonStores.Application.Common;
using ArggonStores.Application.Sales;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ArggonStores.Tests.Services;

public class WebhookEventProcessorUnitTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid CartId = Guid.NewGuid();
    private static readonly Guid ProductId = Guid.NewGuid();
    private const string PaymentReference = "123456789";

    private static WebhookEventProcessor CreateProcessor(
        out Mock<IMercadoPagoPaymentReader> paymentReader,
        out Mock<IOrderService> orderService,
        out Mock<IWebhookEventRepository> webhookEventRepository)
    {
        paymentReader = new Mock<IMercadoPagoPaymentReader>();
        orderService = new Mock<IOrderService>();
        webhookEventRepository = new Mock<IWebhookEventRepository>();

        return new WebhookEventProcessor(
            paymentReader.Object,
            orderService.Object,
            webhookEventRepository.Object,
            NullLogger<WebhookEventProcessor>.Instance);
    }

    private static WebhookEvent BuildClaimedWebhookEvent(string providerReference = PaymentReference)
    {
        var webhookEvent = new WebhookEvent(
            Guid.NewGuid(),
            "MercadoPago",
            providerReference,
            "{}",
            DateTime.UtcNow,
            StoreId);
        webhookEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));
        return webhookEvent;
    }

    private static MercadoPagoPaymentDetails BuildPayment(string status, Guid? orderId) => new()
    {
        Status = status,
        ExternalReference = orderId?.ToString()
    };

    // ── Success path ────────────────────────────────────────────────

    [Fact]
    public async Task Process_ApprovedPayment_MarksProcessedAndUpdatesOrder()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EcommerceOrder());

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.True(result.Succeeded);
        Assert.Equal(WebhookEventStatus.Processed, webhookEvent.Status);
        Assert.NotNull(webhookEvent.ProcessedAt);
        orderService.Verify(
            s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Paid.ToString(), It.IsAny<CancellationToken>()),
            Times.Once);
        webhookEventRepository.Verify(r => r.SaveAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── Permanent failures ──────────────────────────────────────────

    [Theory]
    [InlineData("charged_back")]
    [InlineData("")]
    public async Task Process_UnmappedStatus_MarksFailedPermanently(string providerStatus)
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment(providerStatus, Guid.NewGuid()));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.False(result.IsRetryableFailure);
        Assert.Equal(WebhookEventStatus.Failed, webhookEvent.Status);
        Assert.Contains("Unmapped payment status", webhookEvent.LastError);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        webhookEventRepository.Verify(r => r.SaveAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Process_PaymentNotFound_MarksFailedPermanently()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync((MercadoPagoPaymentDetails?)null);

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.False(result.IsRetryableFailure);
        Assert.Equal(WebhookEventStatus.Failed, webhookEvent.Status);
        Assert.Contains("no payment data", webhookEvent.LastError);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Process_MissingExternalReference_MarksFailedPermanently()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", null));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.False(result.IsRetryableFailure);
        Assert.Equal(WebhookEventStatus.Failed, webhookEvent.Status);
        Assert.Contains("external reference", webhookEvent.LastError);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Process_UnknownOrder_MarksFailedPermanently()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((EcommerceOrder?)null);

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.False(result.IsRetryableFailure);
        Assert.Equal(WebhookEventStatus.Failed, webhookEvent.Status);
        Assert.Contains($"unknown order {orderId}", webhookEvent.LastError);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        webhookEventRepository.Verify(r => r.SaveAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── Transient failures ──────────────────────────────────────────

    [Theory]
    [MemberData(nameof(TransientExceptions))]
    public async Task Process_TransientFailure_ReturnsRetryableWithoutMutatingEvent(Exception exception)
    {
        var processor = CreateProcessor(out var paymentReader, out _, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ThrowsAsync(exception);

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.True(result.IsRetryableFailure);
        Assert.Equal(exception.Message, result.Error);
        Assert.Equal(WebhookEventStatus.Processing, webhookEvent.Status);
        Assert.Null(webhookEvent.LastError);
        webhookEventRepository.Verify(r => r.SaveAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    public static TheoryData<Exception> TransientExceptions() => new()
    {
        new HttpRequestException("MP API unreachable"),
        new TimeoutException("MP API timeout"),
        new System.Net.Sockets.SocketException(),
        new DbUpdateException("DB write failed", new InvalidOperationException())
    };

    // Regression for bug-webhook-transient-detection-uses-message-substring:
    // classification must be based on the typed InsufficientStockException, never
    // on message text — the message below deliberately does NOT contain
    // "Insufficient stock" (e.g. localized copy) and must still be retryable.
    [Fact]
    public async Task Process_InsufficientStockValidation_ReturnsRetryableWithoutMutatingEvent()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EcommerceOrder());
        orderService
            .Setup(s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Paid.ToString(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InsufficientStockException("Stock insuficiente para el producto Leche."));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.True(result.IsRetryableFailure);
        Assert.Contains("Stock insuficiente", result.Error);
        Assert.Equal(WebhookEventStatus.Processing, webhookEvent.Status);
        Assert.Null(webhookEvent.LastError);
        webhookEventRepository.Verify(r => r.SaveAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    // A plain DomainValidationException whose message happens to contain the old
    // "Insufficient stock" copy must NOT be retried: only the typed exception is
    // transient (spec-result-error-handling-092).
    [Fact]
    public async Task Process_DomainValidationWithInsufficientStockCopy_IsNotTransient()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EcommerceOrder());
        orderService
            .Setup(s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Paid.ToString(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DomainValidationException("Insufficient stock for product Milk."));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.False(result.IsRetryableFailure);
        Assert.Equal(WebhookEventStatus.Failed, webhookEvent.Status);
        webhookEventRepository.Verify(r => r.SaveAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("Payment transaction not found.")]
    [InlineData("Invalid payment status value.")]
    public async Task Process_PermanentDomainValidation_MarksFailedPermanently(string validationMessage)
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EcommerceOrder());
        orderService
            .Setup(s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Paid.ToString(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DomainValidationException(validationMessage));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.False(result.IsRetryableFailure);
        Assert.Equal(WebhookEventStatus.Failed, webhookEvent.Status);
        Assert.Contains(validationMessage, webhookEvent.LastError);
        webhookEventRepository.Verify(r => r.SaveAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── Replay idempotency ──────────────────────────────────────────

    [Fact]
    public async Task Process_ReplayPaidOnAlreadyPaidOrder_DoesNotDeductStockOrCreateSecondSale()
    {
        var paymentReader = new Mock<IMercadoPagoPaymentReader>();
        var webhookEventRepository = new Mock<IWebhookEventRepository>();
        var orderRepository = new Mock<IOrderRepository>();
        var saleRepository = new Mock<ISaleRepository>();
        var inventoryRepository = new Mock<IStoreInventoryRepository>();
        var stockMovementRepository = new Mock<IStockMovementRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var cartRepository = new Mock<ICartRepository>();
        var saleService = new Mock<ISaleService>();
        var stockVersionService = new Mock<IStockVersionService>();

        var realOrderService = new OrderService(
            orderRepository.Object,
            saleRepository.Object,
            inventoryRepository.Object,
            stockMovementRepository.Object,
            unitOfWork.Object,
            cartRepository.Object,
            saleService.Object,
            stockVersionService.Object,
            new Mock<IOrderChangedPublisher>().Object,
            new Mock<IDbExceptionInspector>().Object);

        var processor = new WebhookEventProcessor(
            paymentReader.Object,
            realOrderService,
            webhookEventRepository.Object,
            NullLogger<WebhookEventProcessor>.Instance);

        var orderId = Guid.NewGuid();
        var order = BuildPendingPaymentOrder(orderId);

        orderRepository
            .Setup(r => r.GetWithTransactionsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        orderRepository
            .Setup(r => r.GetWithItemsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((operation, ct) => operation(ct));
        inventoryRepository
            .Setup(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId));

        var firstEvent = BuildClaimedWebhookEvent();
        var firstResult = await processor.ProcessAsync(firstEvent);

        var secondEvent = BuildClaimedWebhookEvent();
        var secondResult = await processor.ProcessAsync(secondEvent);

        Assert.True(firstResult.Succeeded);
        Assert.True(secondResult.Succeeded);
        Assert.Equal(WebhookEventStatus.Processed, firstEvent.Status);
        Assert.Equal(WebhookEventStatus.Processed, secondEvent.Status);

        saleService.Verify(
            s => s.CreateSaleFromOrderAsync(order, null, It.IsAny<CancellationToken>()),
            Times.Once);
        inventoryRepository.Verify(
            r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()),
            Times.Once);
        stockVersionService.Verify(v => v.BumpAsync(StoreId, It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private static EcommerceOrder BuildPendingPaymentOrder(Guid orderId)
    {
        var order = new EcommerceOrder(
            orderId,
            StoreId,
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
            EcommerceOrderStatus.PendingPayment,
            PaymentStatus.Pending,
            null);
        order.Items =
        [
            new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Milk", "1234567890", 10m, 2m, 0.21m, 20m, 4.20m, 24.20m)
        ];
        order.PaymentTransactions =
        [
            new PaymentTransaction(Guid.NewGuid(), orderId, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow)
        ];
        return order;
    }
}
