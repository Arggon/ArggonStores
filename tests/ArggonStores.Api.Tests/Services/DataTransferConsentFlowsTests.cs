using ArggonStores.Application.Auth;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Common;
using ArggonStores.Application.Legal;
using ArggonStores.Application.Orders;
using ArggonStores.Application.Payments;
using ArggonStores.Application.Privacy;
using ArggonStores.Application.Sales;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Privacy;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ArggonStores.Tests.Services;

public class CustomerRegistrationDataTransferConsentTests
{
    private const string ValidPassword = "Passw0rd123";

    private readonly List<string> _calls = [];
    private readonly Mock<ICustomerRepository> _customers = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly RecordingDataTransferConsentRepository _consents;

    public CustomerRegistrationDataTransferConsentTests()
    {
        _consents = new RecordingDataTransferConsentRepository(_calls);
    }

    [Fact]
    public async Task Register_without_the_consent_version_is_rejected_before_any_lookup()
    {
        var service = CreateService(TestDataTransferConsent.Enabled());

        var result = await service.RegisterAsync(BuildRequest());

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal(DataTransferConsentErrorCodes.Missing, result.FirstError.Code);
        Assert.Equal(InternationalTransferConsentService.MissingConsentMessage, result.FirstError.Description);
        _customers.Verify(c => c.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _customers.Verify(c => c.AddAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.Empty(_consents.Added);
    }

    [Theory]
    [InlineData("", DataTransferConsentErrorCodes.Missing)]
    [InlineData("2026-11-30", DataTransferConsentErrorCodes.Outdated)]
    public async Task Register_with_an_absent_or_outdated_consent_version_is_rejected(string? version, string code)
    {
        var service = CreateService(TestDataTransferConsent.Enabled());

        var result = await service.RegisterAsync(BuildRequest(version));

        Assert.True(result.IsError);
        Assert.Equal(code, result.FirstError.Code);
        _customers.Verify(c => c.AddAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Empty(_consents.Added);
    }

    [Fact]
    public async Task Register_with_the_current_consent_version_records_the_consent_of_the_new_account()
    {
        var service = CreateService(TestDataTransferConsent.Enabled());
        Customer? created = null;
        _customers
            .Setup(c => c.AddAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()))
            .Callback<Customer, CancellationToken>((customer, _) =>
            {
                created = customer;
                _calls.Add("customer");
            });

        var result = await service.RegisterAsync(
            BuildRequest(TestDataTransferConsent.TextVersion),
            ipAddress: "203.0.113.20",
            userAgent: "consent-agent/1.0");

        Assert.False(result.IsError);
        var consent = Assert.Single(_consents.Added);
        Assert.Equal(DataTransferConsentSubjectKind.Customer, consent.SubjectKind);
        Assert.Equal(created!.Id, consent.CustomerId);
        Assert.Null(consent.OrderId);
        Assert.Null(consent.StoreId);
        Assert.Equal(TestDataTransferConsent.TextVersion, consent.TextVersion);
        Assert.Equal(InternationalTransferConsentText.DefaultProvider, consent.Provider);
        Assert.Equal(InternationalTransferConsentText.DefaultCountry, consent.Country);
        Assert.Equal(Sha256Of(TestDataTransferConsent.Enabled().Current.Text), consent.TextSha256);
        Assert.Equal("203.0.113.20", consent.IpAddress);
        Assert.Equal("consent-agent/1.0", consent.UserAgent);
        Assert.Equal(new[] { "customer", "consent", "save" }, _calls);
    }

    [Fact]
    public async Task Register_when_the_consent_is_off_requires_nothing_and_records_nothing()
    {
        var service = CreateService(TestDataTransferConsent.Disabled);

        var result = await service.RegisterAsync(BuildRequest(null), ipAddress: "203.0.113.20", userAgent: "consent-agent/1.0");

        Assert.False(result.IsError);
        Assert.Empty(_consents.Added);
        Assert.Equal(new[] { "customer", "save" }, _calls);
    }

    private CustomerAccountService CreateService(IInternationalTransferConsentService consent)
    {
        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(h => h.Hash(It.IsAny<string>())).Returns("hashed-password");
        var tokens = new Mock<ITokenGenerator>();
        tokens.Setup(t => t.GenerateCustomerAccessToken(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns("customer-access-token");
        var refreshTokens = new Mock<IRefreshTokenService>();
        refreshTokens
            .Setup(r => r.IssueCustomerRefreshTokenAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IssuedRefreshToken(
                "customer-refresh-token",
                new RefreshToken
                {
                    Id = Guid.NewGuid(),
                    CustomerId = Guid.NewGuid(),
                    SubjectType = RefreshTokenSubjectType.Customer,
                    TokenHash = "token-hash",
                    ExpiresAt = DateTime.UtcNow.AddDays(7),
                    CreatedAt = DateTime.UtcNow
                }));
        _customers
            .Setup(c => c.AddAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()))
            .Callback<Customer, CancellationToken>((_, _) => _calls.Add("customer"));
        _unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("save"))
            .ReturnsAsync(1);
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.RunAs(It.IsAny<Guid>(), It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        tenant.Setup(t => t.RunAsPlatform(It.IsAny<string>())).Returns(Mock.Of<IDisposable>());

        return new CustomerAccountService(
            _customers.Object,
            Mock.Of<IOrderRepository>(),
            Mock.Of<IStoreRepository>(),
            Mock.Of<ICartRepository>(),
            Mock.Of<IWithdrawalRequestRepository>(),
            hasher.Object,
            tokens.Object,
            refreshTokens.Object,
            _unitOfWork.Object,
            Mock.Of<IPaymentService>(),
            tenant.Object,
            NullLogger<CustomerAccountService>.Instance,
            consent,
            _consents);
    }

    private static CustomerRegisterRequest BuildRequest(string? dataTransferConsentVersion = null) => new()
    {
        Email = "shopper@example.com",
        Password = ValidPassword,
        FullName = "Test Shopper",
        DataTransferConsentVersion = dataTransferConsentVersion
    };

    internal static string Sha256Of(string text) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))
            .ToLowerInvariant();
}

public class CustomerAccountDataTransferConsentTests
{
    private readonly List<string> _calls = [];
    private readonly Mock<ICustomerRepository> _customers = new();
    private readonly Mock<IOrderRepository> _orders = new();
    private readonly Mock<ICartRepository> _carts = new();
    private readonly Mock<IWithdrawalRequestRepository> _withdrawals = new();
    private readonly Mock<IPasswordHasher> _hasher = new();
    private readonly Mock<IRefreshTokenService> _refreshTokens = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly RecordingDataTransferConsentRepository _consents;

    public CustomerAccountDataTransferConsentTests()
    {
        _consents = new RecordingDataTransferConsentRepository(_calls);
    }

    [Fact]
    public async Task Export_lists_the_consent_of_the_account_and_of_their_orders_WithoutTheIpAddressAndTheUserAgent()
    {
        var customer = CustomerWithAddresses();
        var at = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        var orderConsent = DataTransferConsent.ForOrder(
            Guid.NewGuid(), Guid.NewGuid(), customer.Id, "Hostinger International Ltd.", "Brasil", "2026-12-11",
            CustomerRegistrationDataTransferConsentTests.Sha256Of("order"), "es-AR", at.AddMinutes(5), "198.51.100.77", "order-agent");
        var accountConsent = DataTransferConsent.ForCustomer(
            customer.Id, "Hostinger International Ltd.", "Brasil", "2026-12-11",
            CustomerRegistrationDataTransferConsentTests.Sha256Of("account"), "es-AR", at, "198.51.100.77", "account-agent");
        var someoneElses = DataTransferConsent.ForCustomer(
            Guid.NewGuid(), "Hostinger International Ltd.", "Brasil", "2026-12-11",
            CustomerRegistrationDataTransferConsentTests.Sha256Of("someone else"), "es-AR", at, "198.51.100.77", "agent");
        _consents.Seeded.AddRange([orderConsent, someoneElses, accountConsent]);
        _customers.Setup(c => c.GetWithAddressesAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync(customer);
        _orders.Setup(o => o.GetByCustomerForExportAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _carts.Setup(c => c.GetByCustomerForExportAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _withdrawals.Setup(w => w.GetByCustomerForExportAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _refreshTokens.Setup(r => r.GetSessionsForCustomerAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var export = (await CreateService(TestDataTransferConsent.Enabled()).ExportDataAsync(customer.Id)).Value;

        Assert.Equal(2, export.DataTransferConsents.Count);
        Assert.Equal("Customer", export.DataTransferConsents[0].SubjectKind);
        Assert.Null(export.DataTransferConsents[0].OrderId);
        Assert.Equal(at, export.DataTransferConsents[0].ConsentedAt);
        Assert.Equal("Order", export.DataTransferConsents[1].SubjectKind);
        Assert.Equal(orderConsent.OrderId, export.DataTransferConsents[1].OrderId);
        Assert.Equal(at.AddMinutes(5), export.DataTransferConsents[1].ConsentedAt);
        Assert.All(export.DataTransferConsents, consent =>
        {
            Assert.Equal("2026-12-11", consent.TextVersion);
            Assert.Equal("Hostinger International Ltd.", consent.Provider);
            Assert.Equal("Brasil", consent.Country);
        });
        var json = System.Text.Json.JsonSerializer.Serialize(export);
        Assert.DoesNotContain("198.51.100.77", json, StringComparison.Ordinal);
        Assert.DoesNotContain("account-agent", json, StringComparison.Ordinal);
        Assert.DoesNotContain("order-agent", json, StringComparison.Ordinal);
        Assert.DoesNotContain("TextSha256", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_ofAnAccountWithoutConsents_leavesTheSectionEmpty()
    {
        var customer = CustomerWithAddresses();
        _customers.Setup(c => c.GetWithAddressesAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync(customer);
        _orders.Setup(o => o.GetByCustomerForExportAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _carts.Setup(c => c.GetByCustomerForExportAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _withdrawals.Setup(w => w.GetByCustomerForExportAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _refreshTokens.Setup(r => r.GetSessionsForCustomerAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var export = (await CreateService(TestDataTransferConsent.Disabled).ExportDataAsync(customer.Id)).Value;

        Assert.Empty(export.DataTransferConsents);
    }

    [Fact]
    public async Task DeleteAccount_removes_the_consents_of_the_account_inside_the_transaction()
    {
        var customer = CustomerWithAddresses();
        _customers.Setup(c => c.GetWithAddressesAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync(customer);
        _orders.Setup(o => o.GetByCustomerForAnonymizationAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _withdrawals.Setup(w => w.GetByCustomerForAnonymizationAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _hasher.Setup(h => h.Verify("Secret123", "hashed-password")).Returns(true);
        _unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task<bool>> operation, CancellationToken ct) =>
            {
                _calls.Add("transaction");
                return operation(ct);
            });
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).Callback(() => _calls.Add("save")).ReturnsAsync(1);

        var result = await CreateService(TestDataTransferConsent.Disabled).DeleteAccountAsync(customer.Id, new CustomerDeleteAccountRequest
        {
            Password = "Secret123",
            Confirmation = "shopper@example.com"
        });

        Assert.False(result.IsError);
        Assert.Equal(new[] { customer.Id }, _consents.RemovedForCustomerIds);
        Assert.Equal(new[] { "transaction", "consents-removed", "save" }, _calls);
    }

    [Fact]
    public async Task DeleteAccount_with_a_wrong_password_keeps_the_consents()
    {
        var customer = CustomerWithAddresses();
        _customers.Setup(c => c.GetWithAddressesAsync(customer.Id, It.IsAny<CancellationToken>())).ReturnsAsync(customer);
        _hasher.Setup(h => h.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns(false);

        var result = await CreateService(TestDataTransferConsent.Disabled).DeleteAccountAsync(customer.Id, new CustomerDeleteAccountRequest
        {
            Password = "wrong",
            Confirmation = "shopper@example.com"
        });

        Assert.True(result.IsError);
        Assert.Empty(_consents.RemovedForCustomerIds);
    }

    private CustomerAccountService CreateService(IInternationalTransferConsentService consent) => new(
        _customers.Object,
        _orders.Object,
        Mock.Of<IStoreRepository>(),
        _carts.Object,
        _withdrawals.Object,
        _hasher.Object,
        Mock.Of<ITokenGenerator>(),
        _refreshTokens.Object,
        _unitOfWork.Object,
        Mock.Of<IPaymentService>(),
        NoOpTenantContext(),
        NullLogger<CustomerAccountService>.Instance,
        consent,
        _consents);

    private static ITenantContext NoOpTenantContext()
    {
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.RunAsPlatform(It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        tenant.Setup(t => t.RunAs(It.IsAny<Guid>(), It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        return tenant.Object;
    }

    private static Customer CustomerWithAddresses() =>
        new(Guid.NewGuid(), "shopper@example.com", "hashed-password", "Shopper Test", "555-0100");
}

public class OrderCreationDataTransferConsentTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid CartId = Guid.NewGuid();
    private static readonly Guid ProductId = Guid.NewGuid();

    private readonly List<string> _calls = [];
    private readonly Mock<ICartRepository> _carts = new();

    [Fact]
    public async Task CreateOrder_without_the_consent_version_is_rejected_before_touching_the_cart()
    {
        var (service, consents) = CreateService(TestDataTransferConsent.Enabled());

        var ex = await Assert.ThrowsAsync<DataTransferConsentRequiredException>(
            () => service.CreateOrderAsync(BuildRequest(null), StoreId));

        Assert.Equal(DataTransferConsentErrorCodes.Missing, ex.Code);
        Assert.Equal(InternationalTransferConsentService.MissingConsentMessage, ex.Message);
        _carts.Verify(c => c.GetWithItemsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Empty(consents.Added);
        Assert.Empty(_calls);
    }

    [Fact]
    public async Task CreateOrder_with_an_outdated_consent_version_is_rejected()
    {
        var (service, consents) = CreateService(TestDataTransferConsent.Enabled());

        var ex = await Assert.ThrowsAsync<DataTransferConsentRequiredException>(
            () => service.CreateOrderAsync(BuildRequest("2026-11-30"), StoreId));

        Assert.Equal(DataTransferConsentErrorCodes.Outdated, ex.Code);
        Assert.Equal(InternationalTransferConsentService.OutdatedConsentMessage, ex.Message);
        Assert.Empty(consents.Added);
    }

    [Fact]
    public async Task CreateOrder_of_a_guest_with_the_current_consent_version_records_one_consent_for_the_order()
    {
        var (service, consents) = CreateService(TestDataTransferConsent.Enabled());

        var order = await service.CreateOrderAsync(
            BuildRequest(TestDataTransferConsent.TextVersion), StoreId, ipAddress: "203.0.113.20", userAgent: "guest-agent");

        var consent = Assert.Single(consents.Added);
        Assert.Equal(DataTransferConsentSubjectKind.Order, consent.SubjectKind);
        Assert.Equal(order.Id, consent.OrderId);
        Assert.Equal(StoreId, consent.StoreId);
        Assert.Null(consent.CustomerId);
        Assert.Equal(TestDataTransferConsent.TextVersion, consent.TextVersion);
        Assert.Equal(
            CustomerRegistrationDataTransferConsentTests.Sha256Of(TestDataTransferConsent.Enabled().Current.Text),
            consent.TextSha256);
        Assert.Equal("203.0.113.20", consent.IpAddress);
        Assert.Equal("guest-agent", consent.UserAgent);
        Assert.Equal(new[] { "order", "consent", "save" }, _calls);
    }

    [Fact]
    public async Task CreateOrder_of_a_signed_in_shopper_ties_the_consent_to_their_account()
    {
        var (service, consents) = CreateService(TestDataTransferConsent.Enabled());
        var customerId = Guid.NewGuid();

        await service.CreateOrderAsync(BuildRequest(TestDataTransferConsent.TextVersion), StoreId, customerId);

        Assert.Equal(customerId, Assert.Single(consents.Added).CustomerId);
    }

    [Fact]
    public async Task CreateOrder_when_the_consent_is_off_records_nothing()
    {
        var (service, consents) = CreateService(TestDataTransferConsent.Disabled);

        var order = await service.CreateOrderAsync(BuildRequest(null), StoreId);

        Assert.NotEqual(Guid.Empty, order.Id);
        Assert.Empty(consents.Added);
        Assert.Equal(new[] { "order", "save" }, _calls);
    }

    private (OrderService Service, RecordingDataTransferConsentRepository Consents) CreateService(
        IInternationalTransferConsentService consent)
    {
        var consents = new RecordingDataTransferConsentRepository(_calls);
        var orders = new Mock<IOrderRepository>();
        var inventory = new Mock<IStoreInventoryRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task<bool>>, CancellationToken>((operation, ct) => operation(ct));
        inventory
            .Setup(r => r.TryDeductStockAtomicallyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        orders
            .Setup(r => r.AddAsync(It.IsAny<EcommerceOrder>(), It.IsAny<CancellationToken>()))
            .Callback<EcommerceOrder, CancellationToken>((_, _) => _calls.Add("order"));
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("save"))
            .ReturnsAsync(1);
        _carts.Setup(c => c.GetWithItemsAsync(CartId, It.IsAny<CancellationToken>())).ReturnsAsync(BuildCart());
        inventory
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 50m, 0, DateTime.UtcNow)]);

        return (new OrderService(
            orders.Object,
            new Mock<ISaleRepository>().Object,
            inventory.Object,
            new Mock<IStockMovementRepository>().Object,
            unitOfWork.Object,
            _carts.Object,
            new Mock<ISaleService>().Object,
            new Mock<IStockVersionService>().Object,
            new Mock<IOrderChangedPublisher>().Object,
            new Mock<IDbExceptionInspector>().Object,
            new TenantContext(NullLogger<TenantContext>.Instance),
            consent,
            consents), consents);
    }

    private static CreateOrderRequest BuildRequest(string? dataTransferConsentVersion) => new()
    {
        CartId = CartId,
        CustomerName = "Jane Doe",
        CustomerEmail = "jane@example.com",
        FulfillmentMethod = "Pickup",
        DataTransferConsentVersion = dataTransferConsentVersion
    };

    private static EcommerceCart BuildCart()
    {
        var cart = new EcommerceCart(CartId, StoreId, DateTime.UtcNow, "jane@example.com", 20m, 4.2m, 24.2m);
        cart.Items =
        [
            new EcommerceCartItem(Guid.NewGuid(), ProductId, "Milk", "1234567890", 10m, 2m, 0.21m, 20m, 4.2m, 24.2m)
        ];
        return cart;
    }
}

public class StoreRegistrationDataTransferConsentTests
{
    private readonly List<string> _calls = [];
    private readonly Mock<IMerchantAgreementAcceptanceService> _agreements = new();
    private readonly Mock<IStoreRepository> _stores = new();
    private readonly Mock<IUserRepository> _users = new();
    private readonly RecordingDataTransferConsentRepository _consents;

    public StoreRegistrationDataTransferConsentTests()
    {
        _consents = new RecordingDataTransferConsentRepository(_calls);
        _agreements.SetupGet(a => a.IsPublished).Returns(true);
        _agreements
            .Setup(a => a.RecordSignupAcceptancesAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<UserRole>(), It.IsAny<string?>(), It.IsAny<DateTime>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("agreements"));
    }

    [Theory]
    [InlineData("", DataTransferConsentErrorCodes.Missing)]
    [InlineData("2026-11-30", DataTransferConsentErrorCodes.Outdated)]
    public async Task Register_without_a_current_consent_version_is_rejected_before_any_lookup(string? version, string code)
    {
        var service = CreateService(TestDataTransferConsent.Enabled());

        var result = await service.RegisterAsync(BuildRequest(version));

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal(code, result.FirstError.Code);
        Assert.Equal(
            code == DataTransferConsentErrorCodes.Missing
                ? InternationalTransferConsentService.MissingConsentMessage
                : InternationalTransferConsentService.OutdatedConsentMessage,
            result.FirstError.Description);
        Assert.Equal(code, result.FirstError.Metadata![CartErrorCodes.CodeKey]);
        Assert.Equal(
            code == DataTransferConsentErrorCodes.Missing
                ? InternationalTransferConsentService.MissingConsentDetailEn
                : InternationalTransferConsentService.OutdatedConsentDetailEn,
            result.FirstError.Metadata![MerchantAgreementErrorCodes.DetailEnKey]);
        _stores.Verify(r => r.GetBySubdomainAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _users.Verify(r => r.GetByUsernameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _agreements.Verify(
            a => a.RecordSignupAcceptancesAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<UserRole>(), It.IsAny<string?>(), It.IsAny<DateTime>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Empty(_consents.Added);
        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Register_with_the_current_consent_version_records_the_consent_of_the_new_store()
    {
        var service = CreateService(TestDataTransferConsent.Enabled());

        var result = await service.RegisterAsync(
            BuildRequest(TestDataTransferConsent.TextVersion),
            clientIpAddress: "203.0.113.30",
            clientUserAgent: "owner-agent");

        Assert.False(result.IsError);
        var consent = Assert.Single(_consents.Added);
        Assert.Equal(DataTransferConsentSubjectKind.Store, consent.SubjectKind);
        Assert.Equal(result.Value.StoreId, consent.StoreId);
        Assert.Null(consent.CustomerId);
        Assert.Null(consent.OrderId);
        Assert.Equal(TestDataTransferConsent.TextVersion, consent.TextVersion);
        Assert.Equal(
            CustomerRegistrationDataTransferConsentTests.Sha256Of(TestDataTransferConsent.Enabled().Current.Text),
            consent.TextSha256);
        Assert.Equal("203.0.113.30", consent.IpAddress);
        Assert.Equal("owner-agent", consent.UserAgent);
        Assert.Equal(new[] { "tenant", "agreements", "consent", "save" }, _calls);
    }

    [Fact]
    public async Task Register_when_the_consent_is_off_records_nothing()
    {
        var service = CreateService(TestDataTransferConsent.Disabled);

        var result = await service.RegisterAsync(BuildRequest(null));

        Assert.False(result.IsError);
        Assert.Empty(_consents.Added);
        Assert.Equal(new[] { "tenant", "agreements", "save" }, _calls);
    }

    private StoreService CreateService(IInternationalTransferConsentService consent)
    {
        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(h => h.Hash(It.IsAny<string>())).Returns("hashed-password");
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).Callback(() => _calls.Add("save")).ReturnsAsync(1);
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.RunAs(It.IsAny<Guid>(), It.IsAny<string>())).Returns(() =>
        {
            _calls.Add("tenant");
            return Mock.Of<IDisposable>();
        });

        return new StoreService(
            _stores.Object,
            _users.Object,
            new Mock<IStoreSettingsRepository>().Object,
            unitOfWork.Object,
            hasher.Object,
            new Mock<IRefreshTokenRepository>().Object,
            new Mock<IStoreActivityChecker>().Object,
            new Mock<ITrialSubscriptionOnRegister>().Object,
            _agreements.Object,
            tenant.Object,
            consent,
            _consents);
    }

    private static CreateStoreDto BuildRequest(string? dataTransferConsentVersion) => new()
    {
        Name = "My Store",
        Address = "123 Main St",
        Email = "owner@example.com",
        Cuit = "20-12345678-6",
        Subdomain = "mystore",
        OwnerUsername = "owner",
        OwnerPassword = "secret123",
        AcceptTerms = true,
        AcceptDpa = true,
        DataTransferConsentVersion = dataTransferConsentVersion
    };
}
