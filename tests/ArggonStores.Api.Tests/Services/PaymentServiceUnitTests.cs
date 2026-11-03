using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using Moq;

namespace ArggonStores.Tests.Services;

public class PaymentServiceUnitTests
{
    private static readonly Guid OrderId = Guid.NewGuid();
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid ProductId = Guid.NewGuid();
    private const string InitPoint = "https://sandbox.mercadopago.com.ar/checkout/v1/redirect?pref=pref-123";
    private const string PreferenceId = "pref-123";

    private static PaymentService CreateService(
        out Mock<IPaymentTransactionRepository> transactionRepository,
        out Mock<IUserRepository> userRepository,
        out Mock<IUnitOfWork> unitOfWork,
        out Mock<IMercadoPagoGateway> gateway)
    {
        transactionRepository = new Mock<IPaymentTransactionRepository>();
        userRepository = new Mock<IUserRepository>();
        unitOfWork = new Mock<IUnitOfWork>();
        gateway = new Mock<IMercadoPagoGateway>();

        transactionRepository
            .Setup(r => r.ListByOrderIdAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new List<PaymentTransaction>());

        gateway
            .Setup(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.IsAny<MercadoPagoPreferenceRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoPreferenceResult { InitPoint = InitPoint, PreferenceId = PreferenceId });
        gateway
            .Setup(g => g.ProcessCardPaymentAsync(It.IsAny<Guid>(), It.IsAny<MercadoPagoCardPaymentRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoCardPaymentResult());

        return new PaymentService(
            transactionRepository.Object,
            userRepository.Object,
            unitOfWork.Object,
            gateway.Object);
    }

    private static List<PaymentTransaction> Rows(params PaymentTransaction?[] rows) => rows.OfType<PaymentTransaction>().ToList();

    private static EcommerceOrder BuildOrder()
    {
        var order = new EcommerceOrder(
            OrderId,
            StoreId,
            Guid.NewGuid(),
            "order-token",
            "Jane Doe",
            "jane@example.com",
            null,
            FulfillmentMethod.Delivery,
            null,
            null,
            null,
            null,
            null,
            null,
            100m,
            10m,
            110m,
            DateTime.UtcNow);
        order.Items =
        [
            new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Milk", "1234567890", 10m, 2m, 0.21m, 20m, 4.20m, 24.20m)
        ];
        return order;
    }

    // ── CreatePaymentPreferenceAsync ─────────────────────────────────

    [Fact]
    public async Task CreatePaymentPreference_NoExistingTransaction_CreatesAndStoresPendingTransaction()
    {
        var service = CreateService(out var transactionRepository, out _, out var unitOfWork, out _);

        transactionRepository
            .Setup(r => r.ListByOrderIdAsync(OrderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows((PaymentTransaction?)null));

        var order = BuildOrder();

        var result = await service.CreatePaymentPreferenceAsync(OrderId, order);

        Assert.Equal(InitPoint, result.InitPoint);
        Assert.Equal(PreferenceId, result.PreferenceId);

        transactionRepository.Verify(r => r.AddAsync(It.Is<PaymentTransaction>(t =>
            t.EcommerceOrderId == OrderId &&
            t.Provider == "MercadoPago" &&
            t.Amount == 110m &&
            t.Status == PaymentStatus.Pending &&
            t.ProviderReference == PreferenceId), It.IsAny<CancellationToken>()), Times.Once);
        unitOfWork.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreatePaymentPreference_ExistingPendingTransaction_UpdatesProviderReferenceWithoutDuplicating()
    {
        var service = CreateService(out var transactionRepository, out _, out _, out _);

        var existing = new PaymentTransaction(Guid.NewGuid(), StoreId, OrderId, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow);
        transactionRepository
            .Setup(r => r.ListByOrderIdAsync(OrderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows(existing));

        var order = BuildOrder();

        var result = await service.CreatePaymentPreferenceAsync(OrderId, order);

        Assert.Equal(PreferenceId, result.PreferenceId);
        Assert.Equal(PreferenceId, existing.ProviderReference);
        transactionRepository.Verify(r => r.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreatePaymentPreference_PaidOrder_Throws()
    {
        var service = CreateService(out var transactionRepository, out _, out _, out _);

        var paid = new PaymentTransaction(Guid.NewGuid(), StoreId, OrderId, "MercadoPago", 110m, PaymentStatus.Paid, DateTime.UtcNow);
        transactionRepository
            .Setup(r => r.ListByOrderIdAsync(OrderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows(paid));

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.CreatePaymentPreferenceAsync(OrderId, BuildOrder()));
        Assert.Equal("Este pedido ya fue pagado.", ex.Message);
    }

    [Fact]
    public async Task CreatePaymentPreference_BuildsPreferenceItemsFromOrder()
    {
        var service = CreateService(out var transactionRepository, out _, out _, out var gateway);

        transactionRepository
            .Setup(r => r.ListByOrderIdAsync(OrderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows((PaymentTransaction?)null));

        var order = BuildOrder();

        await service.CreatePaymentPreferenceAsync(OrderId, order);

        gateway.Verify(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.Is<MercadoPagoPreferenceRequest>(r =>
            r.ExternalReference == OrderId.ToString() &&
            r.Items.Count == 1 &&
            r.Items[0].ExternalId == "1234567890" &&
            r.Items[0].Title == "Milk" &&
            r.Items[0].UnitPrice == 10m &&
            r.Items[0].Quantity == 2)), Times.Once);
    }

    [Fact]
    public async Task CreatePaymentPreference_WithStoreSubdomain_SendsStorefrontReturnForThatOrder()
    {
        var service = CreateService(out var transactionRepository, out _, out _, out var gateway);
        transactionRepository
            .Setup(r => r.ListByOrderIdAsync(OrderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows((PaymentTransaction?)null));

        await service.CreatePaymentPreferenceAsync(OrderId, BuildOrder(), storeSubdomain: "tienda-a");

        gateway.Verify(g => g.CreatePreferenceAsync(StoreId, It.Is<MercadoPagoPreferenceRequest>(r =>
            r.StorefrontReturn != null &&
            r.StorefrontReturn.StoreSubdomain == "tienda-a" &&
            r.StorefrontReturn.OrderId == OrderId), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreatePaymentPreference_WithoutStoreSubdomain_SendsNoStorefrontReturn()
    {
        var service = CreateService(out var transactionRepository, out _, out _, out var gateway);
        transactionRepository
            .Setup(r => r.ListByOrderIdAsync(OrderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows((PaymentTransaction?)null));

        await service.CreatePaymentPreferenceAsync(OrderId, BuildOrder());

        gateway.Verify(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.Is<MercadoPagoPreferenceRequest>(r =>
            r.StorefrontReturn == null), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAccountPaymentPreference_SendsAccountReturnForThatOrder_AndNoStorefrontReturn()
    {
        var service = CreateService(out var transactionRepository, out _, out _, out var gateway);
        transactionRepository
            .Setup(r => r.ListByOrderIdAsync(OrderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows((PaymentTransaction?)null));

        var (initPoint, _) = await service.CreateAccountPaymentPreferenceAsync(OrderId, BuildOrder());

        Assert.Equal(InitPoint, initPoint);
        gateway.Verify(g => g.CreatePreferenceAsync(StoreId, It.Is<MercadoPagoPreferenceRequest>(r =>
            r.AccountReturnOrderId == OrderId &&
            r.StorefrontReturn == null), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreatePaymentPreference_Storefront_SendsNoAccountReturn()
    {
        var service = CreateService(out var transactionRepository, out _, out _, out var gateway);
        transactionRepository
            .Setup(r => r.ListByOrderIdAsync(OrderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows((PaymentTransaction?)null));

        await service.CreatePaymentPreferenceAsync(OrderId, BuildOrder(), storeSubdomain: "tienda-a");

        gateway.Verify(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.Is<MercadoPagoPreferenceRequest>(r =>
            r.AccountReturnOrderId == null), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreatePaymentPreference_FractionalWeightQuantity_SendsQuantityOneWithLineTotalAsUnitPrice()
    {
        var service = CreateService(out var transactionRepository, out _, out _, out var gateway);

        transactionRepository
            .Setup(r => r.ListByOrderIdAsync(OrderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows((PaymentTransaction?)null));

        // Weight-based line: 0.5 kg at $1.39/kg — MercadoPago rejects quantity 0.
        var order = BuildOrder();
        order.Items =
        [
            new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Bananas", "1234567890", 1.39m, 0.5m, 0m, 0.695m, 0m, 0.695m)
        ];

        await service.CreatePaymentPreferenceAsync(OrderId, order);

        gateway.Verify(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.Is<MercadoPagoPreferenceRequest>(r =>
            r.Items.Count == 1 &&
            r.Items[0].Quantity == 1 &&
            r.Items[0].UnitPrice == 0.695m)), Times.Once);
    }

    // ── CreatePosPaymentPreferenceAsync ──────────────────────────────

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task CreatePosPaymentPreference_NonPositiveAmount_Throws(decimal amount)
    {
        var service = CreateService(out _, out _, out _, out _);

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.CreatePosPaymentPreferenceAsync(StoreId, amount, "sale-1", Guid.NewGuid()));
        Assert.Equal("Amount must be greater than zero.", ex.Message);
    }

    [Fact]
    public async Task CreatePosPaymentPreference_WithoutUser_UsesDefaultPayerName()
    {
        var service = CreateService(out _, out var userRepository, out _, out var gateway);

        var userId = Guid.NewGuid();
        userRepository
            .Setup(r => r.GetByIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var result = await service.CreatePosPaymentPreferenceAsync(StoreId, 150.75m, "sale-1", userId);

        Assert.Equal(InitPoint, result.InitPoint);
        gateway.Verify(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.Is<MercadoPagoPreferenceRequest>(r =>
            r.PayerFirstName == "Cliente" &&
            r.PayerSurname == "POS" &&
            r.ExternalReference == "sale-1" &&
            r.Items.Count == 1 &&
            r.Items[0].UnitPrice == 150.75m)), Times.Once);
    }

    [Fact]
    public async Task CreatePosPaymentPreference_WithUser_SplitsFullNameIntoPayerFields()
    {
        var service = CreateService(out _, out var userRepository, out _, out var gateway);

        var userId = Guid.NewGuid();
        userRepository
            .Setup(r => r.GetByIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Id = userId, FullName = "Juan Perez Lopez" });

        await service.CreatePosPaymentPreferenceAsync(StoreId, 100m, "sale-2", userId);

        gateway.Verify(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.Is<MercadoPagoPreferenceRequest>(r =>
            r.PayerFirstName == "Juan" &&
            r.PayerSurname == "Perez Lopez")), Times.Once);
    }

    [Fact]
    public async Task CreatePosPaymentPreference_BlankExternalReference_GeneratesGuidReference()
    {
        var service = CreateService(out _, out _, out _, out var gateway);

        MercadoPagoPreferenceRequest? captured = null;
        gateway
            .Setup(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.IsAny<MercadoPagoPreferenceRequest>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, MercadoPagoPreferenceRequest, CancellationToken>((_, r, _) => captured = r)
            .ReturnsAsync(new MercadoPagoPreferenceResult { InitPoint = InitPoint, PreferenceId = PreferenceId });

        await service.CreatePosPaymentPreferenceAsync(StoreId, 80m, "   ", Guid.NewGuid());

        Assert.NotNull(captured);
        Assert.False(string.IsNullOrWhiteSpace(captured.ExternalReference));
        Assert.True(Guid.TryParse(captured.ExternalReference, out _));
    }

    // ── ProcessCardPaymentAsync ──────────────────────────────────────

    [Fact]
    public async Task ProcessCardPayment_GatewaySuccess_ReturnsGatewayOutcome()
    {
        var service = CreateService(out _, out _, out _, out var gateway);

        gateway
            .Setup(g => g.ProcessCardPaymentAsync(It.IsAny<Guid>(), It.IsAny<MercadoPagoCardPaymentRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoCardPaymentResult { Success = true, PaymentId = 42, StatusDetail = "approved", ErrorMessage = null });

        var result = await service.ProcessCardPaymentAsync(StoreId, "tok_123", "visa", 3, null, "buyer@example.com", 99.90m, "sale-ref");

        Assert.True(result.Success);
        Assert.Equal(42, result.PaymentId);
        Assert.Equal("approved", result.StatusDetail);
        Assert.Null(result.ErrorMessage);
    }

    [Fact]
    public async Task ProcessCardPayment_GatewayFailure_ReturnsFailureWithMessage()
    {
        var service = CreateService(out _, out _, out _, out var gateway);

        gateway
            .Setup(g => g.ProcessCardPaymentAsync(It.IsAny<Guid>(), It.IsAny<MercadoPagoCardPaymentRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoCardPaymentResult { Success = false, PaymentId = null, StatusDetail = null, ErrorMessage = "insufficient funds" });

        var result = await service.ProcessCardPaymentAsync(StoreId, "tok_999", "master", 1, null, "buyer@example.com", 50m, "sale-ref");

        Assert.False(result.Success);
        Assert.Null(result.PaymentId);
        Assert.Null(result.StatusDetail);
        Assert.Equal("insufficient funds", result.ErrorMessage);
    }

    [Fact]
    public async Task ProcessCardPayment_ForwardsRequestFieldsToGateway()
    {
        var service = CreateService(out _, out _, out _, out var gateway);

        await service.ProcessCardPaymentAsync(StoreId, "tok_abc", "amex", 6, "issuer-1", "buyer@example.com", 250m, "sale-ref-42");

        gateway.Verify(g => g.ProcessCardPaymentAsync(It.IsAny<Guid>(), It.Is<MercadoPagoCardPaymentRequest>(r =>
            r.Token == "tok_abc" &&
            r.PaymentMethodId == "amex" &&
            r.Installments == 6 &&
            r.IssuerId == "issuer-1" &&
            r.PayerEmail == "buyer@example.com" &&
            r.Amount == 250m &&
            r.ExternalReference == "sale-ref-42")), Times.Once);
    }

    // ── GetPublicKey / GetTransactionByOrderIdAsync ──────────────────

    [Fact]
    public void GetPublicKey_ReturnsGatewayPublicKey()
    {
        var service = CreateService(out _, out _, out _, out var gateway);

        gateway.Setup(g => g.GetPublicKey()).Returns("APP_USR-123");

        Assert.Equal("APP_USR-123", service.GetPublicKey());
    }

    [Fact]
    public async Task GetTransactionByOrderId_ReturnsRepositoryResult()
    {
        var service = CreateService(out var transactionRepository, out _, out _, out _);

        var transaction = new PaymentTransaction(Guid.NewGuid(), StoreId, OrderId, "MercadoPago", 110m, PaymentStatus.Pending, DateTime.UtcNow);
        transactionRepository
            .Setup(r => r.GetByOrderIdAsync(OrderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        var result = await service.GetTransactionByOrderIdAsync(OrderId, StoreId);

        Assert.Same(transaction, result);
    }

    // ── #885: retry after a failed or pending payment ─────────────────

    private static readonly DateTime RetryNow = new(2026, 10, 24, 15, 0, 0, DateTimeKind.Utc);

    private static PaymentService CreateRetryService(
        out Mock<IPaymentTransactionRepository> transactionRepository,
        out Mock<IUnitOfWork> unitOfWork,
        out Mock<IMercadoPagoGateway> gateway)
    {
        CreateService(out transactionRepository, out var userRepository, out unitOfWork, out gateway);
        return new PaymentService(
            transactionRepository.Object,
            userRepository.Object,
            unitOfWork.Object,
            gateway.Object,
            new PaymentRetryPolicy(TimeSpan.FromMinutes(60)),
            new FixedTimeProvider(RetryNow));
    }

    private static EcommerceOrder BuildOrder(EcommerceOrderStatus status, PaymentStatus paymentStatus, DateTime createdAt)
    {
        var order = new EcommerceOrder(
            OrderId, StoreId, Guid.NewGuid(), "order-token", "Jane Doe", "jane@example.com", null,
            FulfillmentMethod.Delivery, null, null, null, null, null, null,
            100m, 10m, 110m, createdAt, status, paymentStatus);
        order.Items =
        [
            new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Milk", "1234567890", 10m, 2m, 0.21m, 20m, 4.20m, 24.20m)
        ];
        return order;
    }

    [Fact]
    public async Task CreatePaymentPreference_FailedOrderInsideRetryWindow_ReusesTransactionWithNewPreference()
    {
        var service = CreateRetryService(out var transactionRepository, out var unitOfWork, out var gateway);
        var existing = new PaymentTransaction(Guid.NewGuid(), StoreId, OrderId, "MercadoPago", 110m, PaymentStatus.Failed, RetryNow.AddMinutes(-20), providerReference: "pref-old");
        transactionRepository
            .Setup(r => r.ListByOrderIdAsync(OrderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows(existing));

        var order = BuildOrder(EcommerceOrderStatus.Failed, PaymentStatus.Failed, RetryNow.AddMinutes(-20));

        var result = await service.CreateAccountPaymentPreferenceAsync(OrderId, order);

        Assert.Equal(PreferenceId, result.PreferenceId);
        Assert.Equal(PreferenceId, existing.ProviderReference);
        transactionRepository.Verify(r => r.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
        unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // Security P2 (#907): reopen reuses the open unbound preference via GetPreference
    // while still inside the CreatedAt window — no second CreatePreferenceAsync.
    [Fact]
    public async Task CreatePaymentPreference_PendingRetryWithOpenPreference_ReusesInitPoint_NoSecondCreate()
    {
        var service = CreateRetryService(out var transactionRepository, out _, out var gateway);
        var existing = new PaymentTransaction(Guid.NewGuid(), StoreId, OrderId, "MercadoPago", 110m, PaymentStatus.Pending, RetryNow.AddMinutes(-5), providerReference: "pref-old");
        transactionRepository
            .Setup(r => r.ListByOrderIdAsync(OrderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows(existing));
        const string oldInit = "https://sandbox.mercadopago.com.ar/checkout/v1/redirect?pref=pref-old";
        gateway
            .Setup(g => g.GetPreferenceAsync(StoreId, "pref-old", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoPreferenceResult { InitPoint = oldInit, PreferenceId = "pref-old" });

        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, RetryNow.AddMinutes(-5));

        var first = await service.CreatePaymentPreferenceAsync(OrderId, order, "mi-tienda");
        var second = await service.CreatePaymentPreferenceAsync(OrderId, order, "mi-tienda");

        Assert.Equal(oldInit, first.InitPoint);
        Assert.Equal(first, second);
        Assert.Equal("pref-old", existing.ProviderReference);
        Assert.Equal(PaymentStatus.Pending, existing.Status);
        transactionRepository.Verify(r => r.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
        gateway.Verify(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.IsAny<MercadoPagoPreferenceRequest>(), It.IsAny<CancellationToken>()), Times.Never);
        gateway.Verify(g => g.GetPreferenceAsync(StoreId, "pref-old", It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task CreatePaymentPreference_OpenPreferenceMissingOnMp_CreatesFresh()
    {
        var service = CreateRetryService(out var transactionRepository, out _, out var gateway);
        var existing = new PaymentTransaction(Guid.NewGuid(), StoreId, OrderId, "MercadoPago", 110m, PaymentStatus.Pending, RetryNow.AddMinutes(-5), providerReference: "pref-gone");
        transactionRepository
            .Setup(r => r.ListByOrderIdAsync(OrderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows(existing));
        gateway
            .Setup(g => g.GetPreferenceAsync(StoreId, "pref-gone", It.IsAny<CancellationToken>()))
            .ReturnsAsync((MercadoPagoPreferenceResult?)null);

        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, RetryNow.AddMinutes(-5));

        var result = await service.CreatePaymentPreferenceAsync(OrderId, order, "mi-tienda");

        Assert.Equal(PreferenceId, result.PreferenceId);
        Assert.Equal(PreferenceId, existing.ProviderReference);
        gateway.Verify(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.IsAny<MercadoPagoPreferenceRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreatePaymentPreference_FailedOrderPastRetryWindow_ThrowsExpiredMessage_NoGatewayCall()
    {
        var service = CreateRetryService(out var transactionRepository, out _, out var gateway);
        var order = BuildOrder(EcommerceOrderStatus.Failed, PaymentStatus.Failed, RetryNow.AddMinutes(-61));

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateAccountPaymentPreferenceAsync(OrderId, order));

        Assert.Equal(PaymentRetryPolicy.ExpiredMessage, ex.Message);
        gateway.Verify(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.IsAny<MercadoPagoPreferenceRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Double-charge guard: a paid (or fulfilled) order never opens a preference, even
    // when the oldest transaction row is not the paid one (#759 multi-row orders).
    [Theory]
    [InlineData(EcommerceOrderStatus.Paid, PaymentStatus.Paid)]
    [InlineData(EcommerceOrderStatus.Fulfilled, PaymentStatus.Paid)]
    public async Task CreatePaymentPreference_PaidOrder_Throws_NoGatewayCall(EcommerceOrderStatus status, PaymentStatus paymentStatus)
    {
        var service = CreateRetryService(out var transactionRepository, out _, out var gateway);
        transactionRepository
            .Setup(r => r.ListByOrderIdAsync(OrderId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Rows(new PaymentTransaction(Guid.NewGuid(), StoreId, OrderId, "MercadoPago", 110m, PaymentStatus.Failed, RetryNow.AddMinutes(-10))));
        var order = BuildOrder(status, paymentStatus, RetryNow.AddMinutes(-10));

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.CreatePaymentPreferenceAsync(OrderId, order, "mi-tienda"));

        Assert.Equal("Este pedido ya fue pagado.", ex.Message);
        gateway.Verify(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.IsAny<MercadoPagoPreferenceRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(EcommerceOrderStatus.Cancelled, PaymentStatus.Failed)]
    [InlineData(EcommerceOrderStatus.Cancelled, PaymentStatus.Pending)]
    [InlineData(EcommerceOrderStatus.Draft, PaymentStatus.Pending)]
    public async Task CreatePaymentPreference_NotPayableOrder_Throws_NoGatewayCall(EcommerceOrderStatus status, PaymentStatus paymentStatus)
    {
        var service = CreateRetryService(out _, out _, out var gateway);
        var order = BuildOrder(status, paymentStatus, RetryNow.AddMinutes(-10));

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() => service.CreatePaymentPreferenceAsync(OrderId, order, "mi-tienda"));

        Assert.Equal("Este pedido ya no se puede pagar en línea.", ex.Message);
        gateway.Verify(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.IsAny<MercadoPagoPreferenceRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
    }

    // ── Security P2 on #907: MP preference expiration ─────────────────

    [Fact]
    public async Task CreatePaymentPreference_StorefrontAndAccount_SendCreatedAtPlusWindowAsExpiration()
    {
        var service = CreateRetryService(out _, out _, out var gateway);
        var createdAt = RetryNow.AddMinutes(-20);
        var order = BuildOrder(EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, createdAt);
        var requests = new List<MercadoPagoPreferenceRequest>();
        gateway
            .Setup(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.IsAny<MercadoPagoPreferenceRequest>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, MercadoPagoPreferenceRequest, CancellationToken>((_, r, _) => requests.Add(r))
            .ReturnsAsync(new MercadoPagoPreferenceResult { InitPoint = InitPoint, PreferenceId = PreferenceId });

        await service.CreatePaymentPreferenceAsync(OrderId, order, "mi-tienda");
        await service.CreateAccountPaymentPreferenceAsync(OrderId, order);

        var expected = new DateTimeOffset(createdAt.AddMinutes(60), TimeSpan.Zero);
        Assert.Equal(2, requests.Count);
        Assert.All(requests, r => Assert.Equal(expected, r.ExpiresAt));
    }

    [Fact]
    public async Task CreatePaymentPreference_FailedRetry_KeepsOriginalCreatedAtDeadline()
    {
        var createdAt = RetryNow.AddMinutes(-50);
        var order = BuildOrder(EcommerceOrderStatus.Failed, PaymentStatus.Failed, createdAt);
        var requests = new List<MercadoPagoPreferenceRequest>();

        // First attempt early, retry 45 minutes later: the deadline never moves.
        foreach (var now in new[] { createdAt.AddMinutes(1), RetryNow })
        {
            CreateService(out var transactionRepository, out var userRepository, out var unitOfWork, out var gateway);
            gateway
                .Setup(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.IsAny<MercadoPagoPreferenceRequest>(), It.IsAny<CancellationToken>()))
                .Callback<Guid, MercadoPagoPreferenceRequest, CancellationToken>((_, r, _) => requests.Add(r))
                .ReturnsAsync(new MercadoPagoPreferenceResult { InitPoint = InitPoint, PreferenceId = PreferenceId });
            var service = new PaymentService(
                transactionRepository.Object, userRepository.Object, unitOfWork.Object, gateway.Object,
                new PaymentRetryPolicy(TimeSpan.FromMinutes(60)), new FixedTimeProvider(now));

            await service.CreateAccountPaymentPreferenceAsync(OrderId, order);
        }

        var expected = new DateTimeOffset(createdAt.AddMinutes(60), TimeSpan.Zero);
        Assert.Equal(2, requests.Count);
        Assert.All(requests, r => Assert.Equal(expected, r.ExpiresAt));
    }

    [Fact]
    public async Task CreatePosPaymentPreference_SendsNoExpiration()
    {
        var service = CreateRetryService(out _, out _, out var gateway);
        MercadoPagoPreferenceRequest? captured = null;
        gateway
            .Setup(g => g.CreatePreferenceAsync(It.IsAny<Guid>(), It.IsAny<MercadoPagoPreferenceRequest>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, MercadoPagoPreferenceRequest, CancellationToken>((_, r, _) => captured = r)
            .ReturnsAsync(new MercadoPagoPreferenceResult { InitPoint = InitPoint, PreferenceId = PreferenceId });

        await service.CreatePosPaymentPreferenceAsync(StoreId, 10m, "pos-ref", Guid.NewGuid());

        Assert.NotNull(captured);
        Assert.Null(captured!.ExpiresAt);
    }
}
