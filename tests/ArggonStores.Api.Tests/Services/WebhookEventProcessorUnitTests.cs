using ArggonStores.Infrastructure.Tenancy;
using Microsoft.Extensions.Logging;
using ArggonStores.Tests.Common;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Payments;
using ArggonStores.Application.Common;
using ArggonStores.Application.Sales;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Services;

public class WebhookEventProcessorUnitTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid CartId = Guid.NewGuid();
    private static readonly Guid ProductId = Guid.NewGuid();
    private const string PaymentReference = "123456789";
    private const string StoreCollectorId = "777000111";
    private const string StoreUserId = "777000222";
    private const string Currency = "ARS";
    private const decimal OrderTotal = 110m;

    private static Mock<IStoreMercadoPagoResolver> CreateResolver(string? collectorId = StoreCollectorId, string? userId = StoreUserId)
    {
        var resolver = new Mock<IStoreMercadoPagoResolver>();
        resolver
            .Setup(r => r.ResolveAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreMercadoPagoCredentials
            {
                AccessToken = "TEST_ACCESS_TOKEN",
                CollectorId = collectorId,
                UserId = userId
            });
        return resolver;
    }

    private static IMercadoPagoPaymentVerifier CreateVerifier(IStoreMercadoPagoResolver? resolver = null) =>
        new MercadoPagoPaymentVerifier(
            resolver ?? CreateResolver().Object,
            Options.Create(new PosSettings { CurrencyCode = Currency }));

    private static WebhookEventProcessor NewProcessor(
        IMercadoPagoPaymentReader paymentReader,
        IOrderService orderService,
        IWebhookEventRepository webhookEventRepository,
        IStoreMercadoPagoResolver? resolver = null) =>
        new(
            paymentReader,
            orderService,
            webhookEventRepository,
            CreateVerifier(resolver),
            NullLogger<WebhookEventProcessor>.Instance);

    private static WebhookEventProcessor CreateProcessor(
        out Mock<IMercadoPagoPaymentReader> paymentReader,
        out Mock<IOrderService> orderService,
        out Mock<IWebhookEventRepository> webhookEventRepository,
        IStoreMercadoPagoResolver? resolver = null)
    {
        paymentReader = new Mock<IMercadoPagoPaymentReader>();
        orderService = new Mock<IOrderService>();
        webhookEventRepository = new Mock<IWebhookEventRepository>();

        return NewProcessor(paymentReader.Object, orderService.Object, webhookEventRepository.Object, resolver);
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

    private static MercadoPagoPaymentDetails BuildPayment(
        string status,
        Guid? orderId,
        decimal? amount = OrderTotal,
        string? currency = Currency,
        string? collectorId = StoreCollectorId,
        string? id = PaymentReference) => new()
        {
            Id = id,
            Status = status,
            ExternalReference = orderId?.ToString(),
            TransactionAmount = amount,
            CurrencyId = currency,
            CollectorId = collectorId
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
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.True(result.Succeeded);
        Assert.Equal(WebhookEventStatus.Processed, webhookEvent.Status);
        Assert.NotNull(webhookEvent.ProcessedAt);
        orderService.Verify(
            s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Paid.ToString(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        webhookEventRepository.Verify(r => r.SaveOutcomeAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // #746 round 4: the outcome is persisted through SaveOutcomeAsync (by id), so a
    // ChangeTracker.Clear() in the payment transaction cannot drop it. Capture the
    // status at the moment it is written.
    [Fact]
    public async Task Process_ApprovedPayment_PersistsProcessedOutcomeForThisEvent()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();
        WebhookEventStatus? persisted = null;

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));
        webhookEventRepository
            .Setup(r => r.SaveOutcomeAsync(webhookEvent, It.IsAny<CancellationToken>()))
            .Callback<WebhookEvent, CancellationToken>((e, _) => persisted = e.Status)
            .ReturnsAsync(true);

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.True(result.Succeeded);
        Assert.Equal(WebhookEventStatus.Processed, persisted);
        webhookEventRepository.Verify(r => r.SaveAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    // Security P3-3: a lost lease (SaveOutcomeAsync = false) is logged, not silent.
    [Fact]
    public async Task Process_LeaseLost_LogsWarning()
    {
        var paymentReader = new Mock<IMercadoPagoPaymentReader>();
        var orderService = new Mock<IOrderService>();
        var webhookEventRepository = new Mock<IWebhookEventRepository>();
        var logger = new CapturingLogger<WebhookEventProcessor>();
        var processor = new WebhookEventProcessor(
            paymentReader.Object,
            orderService.Object,
            webhookEventRepository.Object,
            CreateVerifier(),
            logger);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();
        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));
        webhookEventRepository
            .Setup(r => r.SaveOutcomeAsync(webhookEvent, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        await processor.ProcessAsync(webhookEvent);

        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("lease was lost"));
    }

    [Fact]
    public async Task Process_PaidAfterCancellation_PersistsProcessedOutcome_OrderCarriesRefundFlag()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();
        WebhookEventStatus? persisted = null;
        string? persistedError = null;

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));
        orderService
            .Setup(s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Paid.ToString(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new PaymentAfterCancellationException(orderId, PaymentReference));
        webhookEventRepository
            .Setup(r => r.SaveOutcomeAsync(webhookEvent, It.IsAny<CancellationToken>()))
            .Callback<WebhookEvent, CancellationToken>((e, _) => { persisted = e.Status; persistedError = e.LastError; })
            .ReturnsAsync(true);

        var result = await processor.ProcessAsync(webhookEvent);

        // #759: the RefundRequired flag lives on the order now; the event was handled.
        Assert.True(result.Succeeded);
        Assert.Equal(WebhookEventStatus.Processed, persisted);
        Assert.Null(persistedError);
        webhookEventRepository.Verify(r => r.SaveOutcomeAsync(webhookEvent, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Process_ArsPayment_WithDefaultPosSettings_IsAccepted()
    {
        // No PosSettings:CurrencyCode configured (prod today): the default must be ARS,
        // otherwise every real Argentine payment would be rejected on currency.
        var paymentReader = new Mock<IMercadoPagoPaymentReader>();
        var orderService = new Mock<IOrderService>();
        var webhookEventRepository = new Mock<IWebhookEventRepository>();
        var processor = new WebhookEventProcessor(
            paymentReader.Object,
            orderService.Object,
            webhookEventRepository.Object,
            CreateVerifier(),
            NullLogger<WebhookEventProcessor>.Instance);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId, currency: "ARS"));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.Equal("ARS", new PosSettings().CurrencyCode);
        Assert.True(result.Succeeded);
        Assert.Equal(WebhookEventStatus.Processed, webhookEvent.Status);
        orderService.Verify(
            s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Paid.ToString(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // ── #749 refunds, chargebacks, mediation, partial refunds ───────

    [Theory]
    [InlineData("refunded", PaymentReversal.Refunded, EcommerceOrderStatus.Paid)]
    [InlineData("charged_back", PaymentReversal.ChargedBack, EcommerceOrderStatus.Paid)]
    [InlineData("in_mediation", PaymentReversal.InMediation, EcommerceOrderStatus.Paid)]
    [InlineData("refunded", PaymentReversal.Refunded, EcommerceOrderStatus.PendingPayment)]
    [InlineData("charged_back", PaymentReversal.ChargedBack, EcommerceOrderStatus.Refunded)]
    public async Task Process_Reversal_IsAppliedAndProcessed_NotDeadLettered(string providerStatus, PaymentReversal expected, EcommerceOrderStatus orderStatus)
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment(providerStatus, orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId, status: orderStatus));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.True(result.Succeeded);
        Assert.Equal(WebhookEventStatus.Processed, webhookEvent.Status);
        orderService.Verify(
            s => s.ApplyPaymentReversalAsync(orderId, PaymentReference, expected, providerStatus, It.IsAny<decimal?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        webhookEventRepository.Verify(r => r.SaveOutcomeAsync(webhookEvent, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Process_ApprovedWithRefundedAmount_OnPaidOrder_IsPartialRefund()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out _);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();
        var payment = BuildPayment("approved", orderId);

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoPaymentDetails
            {
                Id = payment.Id,
                Status = payment.Status,
                ExternalReference = payment.ExternalReference,
                TransactionAmount = payment.TransactionAmount,
                TransactionAmountRefunded = 30m,
                CurrencyId = payment.CurrencyId,
                CollectorId = payment.CollectorId
            });
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId, status: EcommerceOrderStatus.Paid));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.True(result.Succeeded);
        orderService.Verify(
            s => s.ApplyPaymentReversalAsync(orderId, PaymentReference, PaymentReversal.PartialRefund, "approved", 30m, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Process_Reversal_OrderConcurrencyException_IsRetryable_NotDeadLettered()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("refunded", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId, status: EcommerceOrderStatus.Paid));
        orderService
            .Setup(s => s.ApplyPaymentReversalAsync(orderId, PaymentReference, PaymentReversal.Refunded, "refunded", It.IsAny<decimal?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OrderConcurrencyException("lost the restore race"));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.True(result.IsRetryableFailure);
        Assert.NotEqual(WebhookEventStatus.Failed, webhookEvent.Status);
        Assert.NotEqual(WebhookEventStatus.Processed, webhookEvent.Status);
        webhookEventRepository.Verify(r => r.SaveOutcomeAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Process_InMediation_OnPendingOrder_KeepsPendingMapping()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out _);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("in_mediation", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));

        await processor.ProcessAsync(webhookEvent);

        orderService.Verify(
            s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Pending.ToString(), "in_mediation", It.IsAny<CancellationToken>()),
            Times.Once);
        orderService.Verify(
            s => s.ApplyPaymentReversalAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<PaymentReversal>(), It.IsAny<string?>(), It.IsAny<decimal?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    // ── Permanent failures ──────────────────────────────────────────

    [Theory]
    [InlineData("authorized_unknown")]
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
        orderService.Verify(s => s.UpdatePaymentStatusAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        webhookEventRepository.Verify(r => r.SaveOutcomeAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()), Times.Once);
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
        orderService.Verify(s => s.UpdatePaymentStatusAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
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
        orderService.Verify(s => s.UpdatePaymentStatusAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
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
        orderService.Verify(s => s.UpdatePaymentStatusAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        webhookEventRepository.Verify(r => r.SaveOutcomeAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()), Times.Once);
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
        webhookEventRepository.Verify(r => r.SaveOutcomeAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()), Times.Never);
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
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));
        orderService
            .Setup(s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Paid.ToString(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InsufficientStockException("Stock insuficiente para el producto Leche."));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.True(result.IsRetryableFailure);
        Assert.Contains("Stock insuficiente", result.Error);
        Assert.Equal(WebhookEventStatus.Processing, webhookEvent.Status);
        Assert.Null(webhookEvent.LastError);
        webhookEventRepository.Verify(r => r.SaveOutcomeAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Process_PaymentAfterCancellation_IsProcessedNotDeadLettered()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));
        orderService
            .Setup(s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Paid.ToString(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new PaymentAfterCancellationException(orderId, PaymentReference));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.True(result.Succeeded);
        Assert.False(result.IsRetryableFailure);
        Assert.Equal(WebhookEventStatus.Processed, webhookEvent.Status);
        Assert.Null(webhookEvent.LastError);
        webhookEventRepository.Verify(r => r.SaveOutcomeAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Process_OrderConcurrencyConflict_IsRetryable()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out _);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));
        orderService
            .Setup(s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Paid.ToString(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OrderConcurrencyException("conflict"));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.True(result.IsRetryableFailure);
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
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));
        orderService
            .Setup(s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Paid.ToString(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DomainValidationException("Insufficient stock for product Milk."));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.False(result.IsRetryableFailure);
        Assert.Equal(WebhookEventStatus.Failed, webhookEvent.Status);
        webhookEventRepository.Verify(r => r.SaveOutcomeAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()), Times.Once);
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
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));
        orderService
            .Setup(s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Paid.ToString(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DomainValidationException(validationMessage));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.False(result.IsRetryableFailure);
        Assert.Equal(WebhookEventStatus.Failed, webhookEvent.Status);
        Assert.Contains(validationMessage, webhookEvent.LastError);
        webhookEventRepository.Verify(r => r.SaveOutcomeAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()), Times.Once);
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
            new Mock<IDbExceptionInspector>().Object,
            new TenantContext(NullLogger<TenantContext>.Instance));

        var processor = NewProcessor(paymentReader.Object, realOrderService, webhookEventRepository.Object);

        var orderId = Guid.NewGuid();
        var order = BuildPendingPaymentOrder(orderId);

        orderRepository
            .Setup(r => r.GetWithTransactionsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        orderRepository
            .Setup(r => r.GetWithItemsAndTransactionsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        orderRepository
            .Setup(r => r.GetWithItemsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        // First delivery locks a PendingPayment row; the replay locks the now-Paid row.
        orderRepository
            .SetupSequence(r => r.LockStatusForUpdateAsync(orderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EcommerceOrderStatus.PendingPayment)
            .ReturnsAsync(EcommerceOrderStatus.Paid);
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
            s => s.CreateSaleFromOrderAsync(order, null, It.IsAny<bool>(), It.IsAny<CancellationToken>()),
            Times.Once);
        inventoryRepository.Verify(
            r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, 2m, It.IsAny<CancellationToken>()),
            Times.Once);
        stockVersionService.Verify(v => v.BumpAsync(StoreId, It.IsAny<CancellationToken>()), Times.Once);
        // #759: the replay is decided under the row lock (second transaction), and the same
        // payment id adds no row and raises no flag.
        unitOfWork.Verify(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        var row = Assert.Single(order.PaymentTransactions);
        Assert.Equal(PaymentReference, row.ProviderPaymentId);
        Assert.Equal(OrderAttentionReason.None, order.AttentionReason);
        orderRepository.Verify(r => r.AddPaymentTransaction(It.IsAny<PaymentTransaction>()), Times.Never);
    }

    // ── Security #723: payment must belong to this store, order, amount and account ──

    public static TheoryData<string, Func<Guid, MercadoPagoPaymentDetails>, string> MismatchedPayments() => new()
    {
        { "amount", id => BuildPayment("approved", id, amount: 1m), "amount" },
        { "missing amount", id => BuildPayment("approved", id, amount: null), "amount" },
        { "currency", id => BuildPayment("approved", id, currency: "USD"), "currency" },
        { "missing currency", id => BuildPayment("approved", id, currency: null), "currency" },
        { "collector", id => BuildPayment("approved", id, collectorId: "999999999"), "collector" },
        { "missing collector", id => BuildPayment("approved", id, collectorId: null), "collector" },
        { "payment id", id => BuildPayment("approved", id, id: "555"), "payment id" },
        { "pending wrong amount", id => BuildPayment("pending", id, amount: 1m), "amount" },
        { "missing payment id", id => BuildPayment("approved", id, id: null), "without an id" },
    };

    [Theory]
    [MemberData(nameof(MismatchedPayments))]
    public async Task Process_PaymentNotMatchingOrderOrStore_IsRejectedAndOrderUntouched(
        string caseName, Func<Guid, MercadoPagoPaymentDetails> buildPayment, string expectedReason)
    {
        _ = caseName;
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(buildPayment(orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.False(result.IsRetryableFailure);
        Assert.Equal(WebhookEventStatus.Failed, webhookEvent.Status);
        Assert.StartsWith("Rejected:", webhookEvent.LastError);
        Assert.Contains(expectedReason, webhookEvent.LastError);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Process_ApprovedPaymentForAnotherStoresOrder_IsRejected()
    {
        // Repro from #723: tenant A's own approved payment carries victim B's order id.
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId, storeId: Guid.NewGuid()));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.Equal(WebhookEventStatus.Failed, webhookEvent.Status);
        Assert.Contains("another store", webhookEvent.LastError);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Process_StoreWithoutMercadoPagoAccountIds_FailsClosed()
    {
        var processor = CreateProcessor(
            out var paymentReader, out var orderService, out var webhookEventRepository,
            CreateResolver(collectorId: null, userId: null).Object);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.Equal(WebhookEventStatus.Failed, webhookEvent.Status);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Process_CollectorMatchingStoreUserId_IsAccepted()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out _);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId, collectorId: StoreUserId, currency: "ars"));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.True(result.Succeeded);
        orderService.Verify(
            s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Paid.ToString(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Process_ApprovedPaymentForAlreadyPaidOrder_IsDelegatedToOrderServiceUnderLock()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId, status: EcommerceOrderStatus.Paid));

        var result = await processor.ProcessAsync(webhookEvent);

        // #759: no short-circuit; OrderService decides (same id = no-op, new id = DoubleCharge).
        Assert.True(result.Succeeded);
        Assert.Equal(WebhookEventStatus.Processed, webhookEvent.Status);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, PaymentStatus.Paid.ToString(), "approved", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("pending", "Pending")]
    [InlineData("rejected", "Failed")]
    public async Task Process_NonApprovedStatus_NeverMarksPaid(string providerStatus, string expectedStatus)
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out _);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment(providerStatus, orderId));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));

        await processor.ProcessAsync(webhookEvent);

        orderService.Verify(s => s.UpdatePaymentStatusAsync(orderId, PaymentReference, expectedStatus, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        orderService.Verify(s => s.UpdatePaymentStatusAsync(It.IsAny<Guid>(), It.IsAny<string?>(), PaymentStatus.Paid.ToString(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── Round 2 (#746): ordering, P3-1/P3-2 and concurrency ──────────

    [Fact]
    public async Task Process_PaymentForAnotherAccount_IsRejectedBeforeLoadingTheOrder()
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out var webhookEventRepository);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId, collectorId: "999999999"));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.False(result.Succeeded);
        Assert.Contains("collector", webhookEvent.LastError);
        orderService.Verify(s => s.GetOrderEntityByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        orderService.Verify(
            s => s.UpdatePaymentStatusAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData(110.004)]
    [InlineData(109.995)]
    public async Task Process_AmountEqualAtTwoDecimals_IsAccepted(double paidAmount)
    {
        var processor = CreateProcessor(out var paymentReader, out var orderService, out _);
        var webhookEvent = BuildClaimedWebhookEvent();
        var orderId = Guid.NewGuid();

        paymentReader
            .Setup(r => r.GetPaymentAsync(StoreId, PaymentReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPayment("approved", orderId, amount: (decimal)paidAmount));
        orderService
            .Setup(s => s.GetOrderEntityByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuildPendingPaymentOrder(orderId));

        var result = await processor.ProcessAsync(webhookEvent);

        Assert.True(result.Succeeded, webhookEvent.LastError);
    }

    [Fact]
    public async Task UpdatePaymentStatus_LosesConcurrentPaidRace_IsNoOpWhenOrderEndedPaid()
    {
        var (orderService, orderRepository, unitOfWork, saleService) = CreateRealOrderService();
        var orderId = Guid.NewGuid();
        var pending = BuildPendingPaymentOrder(orderId);
        var paidByWinner = BuildPendingPaymentOrder(orderId, status: EcommerceOrderStatus.Paid);

        orderRepository
            .Setup(r => r.GetWithTransactionsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pending);
        orderRepository
            .Setup(r => r.GetWithItemsAndTransactionsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pending);
        orderRepository
            .SetupSequence(r => r.GetWithItemsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pending)
            .ReturnsAsync(paidByWinner);
        // The row lock taken inside the transaction sees the winner's committed Paid.
        orderRepository
            .Setup(r => r.LockStatusForUpdateAsync(orderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EcommerceOrderStatus.Paid);
        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((operation, ct) => operation(ct));

        var result = await orderService.UpdatePaymentStatusAsync(orderId, PaymentReference, nameof(PaymentStatus.Paid));

        Assert.Equal(orderId, result.Id);
        saleService.Verify(
            s => s.CreateSaleFromOrderAsync(It.IsAny<EcommerceOrder>(), It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()),
            Times.Never);
        unitOfWork.Verify(u => u.ClearChangeTracker(), Times.AtLeastOnce);
        unitOfWork.Verify(
            u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task UpdatePaymentStatus_ConcurrentWriteLeavesOrderUnpaid_ThrowsOrderConcurrencyException()
    {
        var (orderService, orderRepository, unitOfWork, _) = CreateRealOrderService();
        var orderId = Guid.NewGuid();
        var pending = BuildPendingPaymentOrder(orderId);

        orderRepository
            .Setup(r => r.GetWithTransactionsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pending);
        orderRepository
            .Setup(r => r.GetWithItemsAndTransactionsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pending);
        orderRepository
            .Setup(r => r.GetWithItemsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => BuildPendingPaymentOrder(orderId, status: EcommerceOrderStatus.Cancelled));
        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("order changed concurrently"));

        await Assert.ThrowsAsync<OrderConcurrencyException>(
            () => orderService.UpdatePaymentStatusAsync(orderId, PaymentReference, nameof(PaymentStatus.Paid)));
    }

    // Reviewer blocker / Security P2-b (#746): a cancel or expiry committed between the
    // load and the row lock must win. No sale, no stock change, the payment is flagged.
    [Fact]
    public async Task UpdatePaymentStatus_CancelCommittedBeforeLock_ThrowsPaymentAfterCancellation_NoSaleNoStock()
    {
        var (orderService, orderRepository, unitOfWork, saleService) = CreateRealOrderService();
        var orderId = Guid.NewGuid();

        orderRepository
            .Setup(r => r.GetWithTransactionsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => BuildPendingPaymentOrder(orderId));
        orderRepository
            .Setup(r => r.GetWithItemsAndTransactionsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => BuildPendingPaymentOrder(orderId));
        orderRepository
            .Setup(r => r.GetWithItemsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => BuildPendingPaymentOrder(orderId));
        orderRepository
            .Setup(r => r.LockStatusForUpdateAsync(orderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EcommerceOrderStatus.Cancelled);
        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((operation, ct) => operation(ct));

        var ex = await Assert.ThrowsAsync<PaymentAfterCancellationException>(
            () => orderService.UpdatePaymentStatusAsync(orderId, PaymentReference, nameof(PaymentStatus.Paid)));

        Assert.Equal(orderId, ex.OrderId);
        saleService.Verify(
            s => s.CreateSaleFromOrderAsync(It.IsAny<EcommerceOrder>(), It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()),
            Times.Never);
        orderRepository.Verify(r => r.TryConsumeStockReservationAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdatePaymentStatus_LockedRowMissing_ThrowsOrderConcurrencyException()
    {
        var (orderService, orderRepository, unitOfWork, saleService) = CreateRealOrderService();
        var orderId = Guid.NewGuid();

        orderRepository
            .Setup(r => r.GetWithTransactionsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => BuildPendingPaymentOrder(orderId));
        orderRepository
            .Setup(r => r.GetWithItemsAndTransactionsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => BuildPendingPaymentOrder(orderId));
        orderRepository
            .Setup(r => r.GetWithItemsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => BuildPendingPaymentOrder(orderId));
        orderRepository
            .Setup(r => r.LockStatusForUpdateAsync(orderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EcommerceOrderStatus?)null);
        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((operation, ct) => operation(ct));

        await Assert.ThrowsAsync<OrderConcurrencyException>(
            () => orderService.UpdatePaymentStatusAsync(orderId, PaymentReference, nameof(PaymentStatus.Paid)));
        saleService.Verify(
            s => s.CreateSaleFromOrderAsync(It.IsAny<EcommerceOrder>(), It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    // Security P2-a (#746): EnableRetryOnFailure re-runs the transaction delegate. Each
    // attempt must clear the tracker and reload the order, never reuse the graph the
    // failed attempt already mutated.
    [Fact]
    public async Task UpdatePaymentStatus_ExecutionStrategyRetry_ReloadsOrderAndPaysOnce()
    {
        var (orderService, orderRepository, unitOfWork, saleService) = CreateRealOrderService();
        var orderId = Guid.NewGuid();
        var loaded = new List<EcommerceOrder>();

        orderRepository
            .Setup(r => r.GetWithTransactionsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                var fresh = BuildPendingPaymentOrder(orderId);
                loaded.Add(fresh);
                return fresh;
            });
        orderRepository
            .Setup(r => r.GetWithItemsAndTransactionsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                var fresh = BuildPendingPaymentOrder(orderId);
                loaded.Add(fresh);
                return fresh;
            });
        orderRepository
            .Setup(r => r.GetWithItemsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => BuildPendingPaymentOrder(orderId));
        orderRepository
            .Setup(r => r.LockStatusForUpdateAsync(orderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EcommerceOrderStatus.PendingPayment);
        // Reserved order: the paid transition consumes the reservation.
        orderRepository
            .Setup(r => r.TryConsumeStockReservationAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>(async (operation, ct) =>
            {
                // First attempt mutates, then the commit "fails transiently"; the
                // strategy re-runs the same delegate.
                await operation(ct);
                return await operation(ct);
            });
        var saleOrders = new List<EcommerceOrder>();
        saleService
            .Setup(s => s.CreateSaleFromOrderAsync(It.IsAny<EcommerceOrder>(), It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .Callback<EcommerceOrder, string?, bool, CancellationToken>((o, _, _, _) => saleOrders.Add(o));

        var result = await orderService.UpdatePaymentStatusAsync(orderId, PaymentReference, nameof(PaymentStatus.Paid));

        Assert.Equal(nameof(EcommerceOrderStatus.Paid), result.Status);
        unitOfWork.Verify(u => u.ClearChangeTracker(), Times.AtLeast(2));
        Assert.Equal(2, saleOrders.Count);
        Assert.NotSame(saleOrders[0], saleOrders[1]);
        // Each attempt started from a freshly loaded PendingPayment order.
        Assert.Contains(saleOrders[1], loaded);
    }

    private static (OrderService Service, Mock<IOrderRepository> OrderRepository, Mock<IUnitOfWork> UnitOfWork, Mock<ISaleService> SaleService) CreateRealOrderService()
    {
        var orderRepository = new Mock<IOrderRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var saleService = new Mock<ISaleService>();
        var service = new OrderService(
            orderRepository.Object,
            new Mock<ISaleRepository>().Object,
            new Mock<IStoreInventoryRepository>().Object,
            new Mock<IStockMovementRepository>().Object,
            unitOfWork.Object,
            new Mock<ICartRepository>().Object,
            saleService.Object,
            new Mock<IStockVersionService>().Object,
            new Mock<IOrderChangedPublisher>().Object,
            new Mock<IDbExceptionInspector>().Object,
            new TenantContext(NullLogger<TenantContext>.Instance));
        return (service, orderRepository, unitOfWork, saleService);
    }

    private static EcommerceOrder BuildPendingPaymentOrder(
        Guid orderId,
        Guid? storeId = null,
        EcommerceOrderStatus status = EcommerceOrderStatus.PendingPayment)
    {
        var order = new EcommerceOrder(
            orderId,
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
            status == EcommerceOrderStatus.Paid ? PaymentStatus.Paid : PaymentStatus.Pending,
            null);
        order.Items =
        [
            new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Milk", "1234567890", 10m, 2m, 0.21m, 20m, 4.20m, 24.20m)
        ];
        order.PaymentTransactions =
        [
            new PaymentTransaction(Guid.NewGuid(), storeId ?? StoreId, orderId, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow)
        ];
        return order;
    }

    [Fact]
    public void MercadoPagoRateLimitedException_IsTransient_ForWebhookRetry()
    {
        var method = typeof(WebhookEventProcessor).GetMethod(
            "IsTransient",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(method);
        var result = (bool)method!.Invoke(null, [new MercadoPagoRateLimitedException("429", TimeSpan.FromSeconds(1), 429)])!;
        Assert.True(result);
    }

}
