using System.Text.Json;
using ArggonStores.Shared.Products;
using ArggonStores.Application.Payments;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Controllers;

public class PaymentServiceTests : IClassFixture<PostgreSqlDatabaseFixture<PaymentServiceTests>>
{
    private readonly PostgreSqlDatabaseFixture<PaymentServiceTests> _fixture;

    private static readonly Guid StoreId = Guid.NewGuid();

    public PaymentServiceTests(PostgreSqlDatabaseFixture<PaymentServiceTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task CreatePaymentPreferenceAsync_ReturnsInitPoint_AndSetsProviderReference()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        var now = DateTime.UtcNow;
        await context.Stores.AddAsync(new Store(StoreId, "Pay Svc Store", "1 Test St", null, null, null, null, null, null, "pay-svc-1036", now));
        var order = CreateOrder(StoreId);
        await context.EcommerceOrders.AddAsync(order);
        await context.SaveChangesAsync();

        var gateway = CreateSuccessGateway("pref_123", "https://checkout.mercadopago.com/init-point", "https://sandbox.mercadopago.com/init-point");

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            gateway);

        var (initPoint, preferenceId) = await service.CreatePaymentPreferenceAsync(order.Id, order);

        Assert.Equal("https://sandbox.mercadopago.com/init-point", initPoint);
        Assert.Equal("pref_123", preferenceId);

        var transaction = await context.PaymentTransactions.SingleAsync();
        Assert.Equal("pref_123", transaction.ProviderReference);
        Assert.Equal(PaymentStatus.Pending, transaction.Status);
    }

    [Fact]
    public async Task CreatePosPaymentPreferenceAsync_WithValidData_ReturnsInitPointAndPreferenceId()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        var userId = Guid.NewGuid();

        await context.Users.AddAsync(new User
        {
            Id = userId,
            Username = "cashier_pos",
            PasswordHash = "hash",
            FullName = "Cashier POS",
            Role = UserRole.Cashier,
            StoreId = null,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var gateway = new FakeMercadoPagoGateway
        {
            InitId = "https://sandbox.mercadopago.com/init",
            PreferenceId = "pref_pos_123"
        };

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            gateway);

        var (initPoint, preferenceId) = await service.CreatePosPaymentPreferenceAsync(
            StoreId, 100.50m, "ext-ref-123", userId);

        Assert.Equal("https://sandbox.mercadopago.com/init", initPoint);
        Assert.Equal("pref_pos_123", preferenceId);
    }

    [Fact]
    public async Task CreatePosPaymentPreferenceAsync_MissingAccessToken_ThrowsInvalidOperationException()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        var userId = Guid.NewGuid();

        var gateway = new FakeMercadoPagoGateway
        {
            ThrowOnPreference = true,
            ThrowMessage = "MercadoPago access token is not configured."
        };

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            gateway);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreatePosPaymentPreferenceAsync(StoreId, 100m, "ext-ref", userId));

        Assert.Contains("access token", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreatePosPaymentPreferenceAsync_AmountZeroOrLess_ThrowsInvalidOperationException()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            new FakeMercadoPagoGateway());

        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.CreatePosPaymentPreferenceAsync(StoreId, 0m, "ext-ref", Guid.NewGuid()));

        Assert.Contains("Amount must be greater than zero", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreatePosPaymentPreferenceAsync_EmptyExternalReference_GeneratesGuid()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        var userId = Guid.NewGuid();

        await context.Users.AddAsync(new User
        {
            Id = userId,
            Username = "cashier_pos2",
            PasswordHash = "hash",
            FullName = "Cashier POS 2",
            Role = UserRole.Cashier,
            StoreId = null,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var gateway = new FakeMercadoPagoGateway
        {
            InitId = "https://sandbox.mercadopago.com/init",
            PreferenceId = "pref_auto_ref"
        };

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            gateway);

        var (initPoint, preferenceId) = await service.CreatePosPaymentPreferenceAsync(
            StoreId, 50m, "", userId);

        Assert.Equal("https://sandbox.mercadopago.com/init", initPoint);
        Assert.Equal("pref_auto_ref", preferenceId);
    }

    [Fact]
    public async Task ProcessCardPaymentAsync_MissingAccessToken_ReturnsError()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        var gateway = new FakeMercadoPagoGateway
        {
            CardResult = new MercadoPagoCardPaymentResult
            {
                ErrorMessage = "MercadoPago access token is not configured."
            }
        };

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            gateway);

        var (success, paymentId, statusDetail, errorMessage) = await service.ProcessCardPaymentAsync(
            StoreId, "token", "visa", 1, null, "test@test.com", 100m, "ref-123");

        Assert.False(success);
        Assert.Null(paymentId);
        Assert.Null(statusDetail);
        Assert.Contains("access token", errorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProcessCardPaymentAsync_ValidPayment_ReturnsSuccess()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        var gateway = new FakeMercadoPagoGateway
        {
            CardResult = new MercadoPagoCardPaymentResult
            {
                Success = true,
                PaymentId = 98765,
                StatusDetail = "accredited"
            }
        };

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            gateway);

        var (success, paymentId, statusDetail, errorMessage) = await service.ProcessCardPaymentAsync(
            StoreId, "valid_token", "visa", 3, "issuer_123", "cliente@test.com", 150.75m, "ext-ref-card");

        Assert.True(success);
        Assert.Equal(98765L, paymentId);
        Assert.Equal("accredited", statusDetail);
        Assert.Null(errorMessage);
    }

    [Fact]
    public async Task ProcessCardPaymentAsync_RejectedPayment_ReturnsFailureWithDetail()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        var gateway = new FakeMercadoPagoGateway
        {
            CardResult = new MercadoPagoCardPaymentResult
            {
                PaymentId = 54321,
                StatusDetail = "cc_rejected_other_reason",
                ErrorMessage = "Pago rejected: cc_rejected_other_reason"
            }
        };

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            gateway);

        var (success, paymentId, statusDetail, errorMessage) = await service.ProcessCardPaymentAsync(
            StoreId, "rejected_token", "master", 1, null, "cliente@test.com", 50m, "ext-ref-rejected");

        Assert.False(success);
        Assert.Equal(54321L, paymentId);
        Assert.Equal("cc_rejected_other_reason", statusDetail);
        Assert.NotNull(errorMessage);
        Assert.Contains("rejected", errorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetPublicKey_ReturnsConfiguredKey()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();

        var gateway = new FakeMercadoPagoGateway { PublicKey = "MY_PUBLIC_KEY_123" };

        var service = new PaymentService(
            new PaymentTransactionRepository(context),
            new UserRepository(context),
            new UnitOfWork(context),
            gateway);

        var publicKey = service.GetPublicKey();

        Assert.Equal("MY_PUBLIC_KEY_123", publicKey);
    }

    private static FakeMercadoPagoGateway CreateSuccessGateway(string preferenceId, string initPoint, string sandboxInitPoint = "")
    {
        return new FakeMercadoPagoGateway
        {
            PreferenceId = preferenceId,
            InitId = string.IsNullOrWhiteSpace(sandboxInitPoint) ? initPoint : sandboxInitPoint
        };
    }

    private static EcommerceOrder CreateOrder(Guid storeId, Guid? productId = null)
    {
        var now = DateTime.UtcNow;
        var order = new EcommerceOrder(Guid.NewGuid(), storeId, Guid.Empty, null!, "Jane Doe", "jane@example.com", null, FulfillmentMethod.Pickup, null, null, null, null, null, null, 10m, 1m, 11m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now)
        {
            Items = [
                new EcommerceOrderItem(Guid.NewGuid(), productId ?? Guid.NewGuid(), "Test Product", "1234567890", 10m, 1m, 0.1m, 10m, 1m, 11m)
            ],
            PaymentTransactions = [
                new PaymentTransaction(Guid.NewGuid(), storeId, "MercadoPago", 11m, PaymentStatus.Pending, now, null, null, null)
            ]
        };

        return order;
    }

    private sealed class FakeMercadoPagoGateway : IMercadoPagoGateway
    {
        public string PublicKey { get; set; } = string.Empty;
        public string InitId { get; set; } = string.Empty;
        public string PreferenceId { get; set; } = string.Empty;
        public bool ThrowOnPreference { get; set; }
        public string ThrowMessage { get; set; } = string.Empty;
        public MercadoPagoCardPaymentResult CardResult { get; set; } = new();

        public string GetPublicKey() => PublicKey;

        public Task<MercadoPagoPreferenceResult> CreatePreferenceAsync(Guid storeId, MercadoPagoPreferenceRequest request, CancellationToken cancellationToken = default)
        {
            if (ThrowOnPreference)
                throw new InvalidOperationException(ThrowMessage);

            return Task.FromResult(new MercadoPagoPreferenceResult
            {
                InitPoint = InitId,
                PreferenceId = PreferenceId
            });
        }


        public Task<MercadoPagoPreferenceResult?> GetPreferenceAsync(Guid storeId, string preferenceId, CancellationToken cancellationToken = default)
            => Task.FromResult<MercadoPagoPreferenceResult?>(null);

        public Task<MercadoPagoCardPaymentResult> ProcessCardPaymentAsync(Guid storeId, MercadoPagoCardPaymentRequest request, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(CardResult);
        }
    }
}
