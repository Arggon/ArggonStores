using ArggonStores.Application.Auth;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Auth;
using ErrorOr;
using Moq;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Unit tests for <see cref="CustomerAccountService"/> (tasks 2.1 and 2.3):
/// registration with case-insensitive email uniqueness and guest-order claiming,
/// login with lockout counters and generic errors, logout, and profile get/update.
/// (The self-service password reset flow is retired — see
/// spec-customer-accounts-041, Password reset requirement, DEFERRED.)
/// </summary>
public class CustomerAccountServiceUnitTests
{
    private const string ValidPassword = "Passw0rd123";

    private readonly Mock<ICustomerRepository> _customerRepository = new();
    private readonly Mock<IOrderRepository> _orderRepository = new();
    private readonly Mock<IPasswordHasher> _passwordHasher = new();
    private readonly Mock<ITokenGenerator> _tokenGenerator = new();
    private readonly Mock<IRefreshTokenService> _refreshTokenService = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    private CustomerAccountService CreateService()
    {
        _passwordHasher.Reset();
        _passwordHasher
            .Setup(h => h.Hash(It.IsAny<string>()))
            .Returns("hashed-password");
        _passwordHasher
            .Setup(h => h.Verify(It.IsAny<string>(), It.IsAny<string>()))
            .Returns(false);

        _tokenGenerator
            .Setup(t => t.GenerateCustomerAccessToken(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns("customer-access-token");

        _refreshTokenService
            .Setup(r => r.IssueCustomerRefreshTokenAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid customerId, string? _, CancellationToken _) =>
                new IssuedRefreshToken(
                    "customer-refresh-token",
                    new RefreshToken
                    {
                        Id = Guid.NewGuid(),
                        CustomerId = customerId,
                        SubjectType = ArggonStores.Domain.Enums.RefreshTokenSubjectType.Customer,
                        TokenHash = "token-hash",
                        ExpiresAt = DateTime.UtcNow.AddDays(7),
                        CreatedAt = DateTime.UtcNow
                    }));

        return new CustomerAccountService(
            _customerRepository.Object,
            _orderRepository.Object,
            Mock.Of<ArggonStores.Domain.Abstractions.IStoreRepository>(),
            _passwordHasher.Object,
            _tokenGenerator.Object,
            _refreshTokenService.Object,
            _unitOfWork.Object,
            Mock.Of<ArggonStores.Application.Payments.IPaymentService>(),
            CreateNoOpTenantContext());
    }

    private static ITenantContext CreateNoOpTenantContext()
    {
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.RunAs(It.IsAny<Guid>(), It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        tenant.Setup(t => t.RunAsPlatform(It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        return tenant.Object;
    }

    private static CustomerRegisterRequest BuildRegisterRequest(
        string email = "Shopper@Example.com",
        string password = ValidPassword,
        string fullName = "Test Shopper",
        string? phone = "555-0100")
    {
        return new CustomerRegisterRequest
        {
            Email = email,
            Password = password,
            FullName = fullName,
            Phone = phone
        };
    }

    // ── Registration ────────────────────────────────────────────────────────

    [Fact]
    public async Task register_creates_customer_with_normalized_email_and_hashed_password()
    {
        var service = CreateService();

        var result = await service.RegisterAsync(BuildRegisterRequest(email: "  Shopper@Example.COM "));

        Assert.False(result.IsError);
        _customerRepository.Verify(r => r.AddAsync(
            It.Is<Customer>(c => c.Email == "shopper@example.com" && c.PasswordHash == "hashed-password"),
            It.IsAny<CancellationToken>()), Times.Once);
        _passwordHasher.Verify(h => h.Hash(ValidPassword), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task register_rejects_duplicate_email_case_insensitively()
    {
        var service = CreateService();
        var existing = new Customer(Guid.NewGuid(), "shopper@example.com", "existing-hash", "Existing");
        _customerRepository
            .Setup(r => r.GetByEmailAsync("shopper@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await service.RegisterAsync(BuildRegisterRequest(email: "SHOPPER@EXAMPLE.COM"));

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Conflict, result.FirstError.Type);
        _customerRepository.Verify(r => r.AddAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task register_claims_most_recent_unclaimed_guest_order_matching_email()
    {
        var service = CreateService();
        var storeId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var order = new EcommerceOrder(
            orderId, storeId, Guid.NewGuid(), "guest-token", "Guest", "shopper@example.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null, 10m, 1m, 11m, DateTime.UtcNow);
        Customer? added = null;
        _orderRepository
            .Setup(r => r.GetLatestUnclaimedByEmailAsync("shopper@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        _orderRepository
            .Setup(r => r.GetByIdAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        _customerRepository
            .Setup(r => r.AddAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()))
            .Callback<Customer, CancellationToken>((c, _) => added = c);

        var result = await service.RegisterAsync(BuildRegisterRequest());

        Assert.False(result.IsError);
        Assert.NotNull(added);
        Assert.Equal(added!.Id, order.CustomerId);
    }

    [Fact]
    public async Task register_without_matching_guest_order_does_not_touch_orders()
    {
        var service = CreateService();
        _orderRepository
            .Setup(r => r.GetLatestUnclaimedByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((EcommerceOrder?)null);

        var result = await service.RegisterAsync(BuildRegisterRequest());

        Assert.False(result.IsError);
        _orderRepository.Verify(r => r.GetLatestUnclaimedByEmailAsync("shopper@example.com", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task register_returns_session_with_customer_access_and_refresh_tokens()
    {
        var service = CreateService();

        var result = await service.RegisterAsync(BuildRegisterRequest());

        Assert.False(result.IsError);
        Assert.Equal("customer-access-token", result.Value.AccessToken);
        Assert.Equal("customer-refresh-token", result.Value.RawRefreshToken);
        Assert.Equal("shopper@example.com", result.Value.Customer.Email);
        _refreshTokenService.Verify(r => r.IssueCustomerRefreshTokenAsync(
            It.IsAny<Guid>(), null, It.IsAny<CancellationToken>()), Times.Once);
        _tokenGenerator.Verify(t => t.GenerateCustomerAccessToken(
            It.IsAny<Guid>(), "shopper@example.com", "Test Shopper"), Times.Once);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    [InlineData("missing@tld")]
    public async Task register_rejects_invalid_email(string email)
    {
        var service = CreateService();

        var result = await service.RegisterAsync(BuildRegisterRequest(email: email));

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        _customerRepository.Verify(r => r.AddAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short1")]
    [InlineData("alllettersonly")]
    [InlineData("12345678")]
    public async Task register_rejects_weak_passwords(string password)
    {
        var service = CreateService();

        var result = await service.RegisterAsync(BuildRegisterRequest(password: password));

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        _customerRepository.Verify(r => r.AddAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task register_issues_customer_typed_refresh_token_not_staff()
    {
        var service = CreateService();

        var result = await service.RegisterAsync(BuildRegisterRequest());

        Assert.False(result.IsError);
        _refreshTokenService.Verify(r => r.IssueRefreshTokenAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        _refreshTokenService.Verify(r => r.IssueCustomerRefreshTokenAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── Login ───────────────────────────────────────────────────────────────

    private Customer SetupCustomer(string passwordHash = "hashed-password", bool isActive = true)
    {
        var customer = new Customer(Guid.NewGuid(), "shopper@example.com", passwordHash, "Test Shopper", isActive: isActive);

        _customerRepository
            .Setup(r => r.GetByEmailAsync("shopper@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);
        return customer;
    }

    private void SetupValidPassword()
    {
        _passwordHasher
            .Setup(h => h.Verify(It.IsAny<string>(), It.IsAny<string>()))
            .Returns(true);
    }

    [Fact]
    public async Task login_with_valid_credentials_resets_failure_counter_and_returns_session()
    {
        var service = CreateService();
        var customer = SetupCustomer();
        customer.RecordFailedAccess(DateTime.UtcNow, CustomerAccountService.MaxFailedAccessCount, CustomerAccountService.LockoutDuration);
        SetupValidPassword();

        var result = await service.LoginAsync(new CustomerLoginRequest { Email = "shopper@example.com", Password = "whatever" });

        Assert.False(result.IsError);
        Assert.Equal(0, customer.FailedAccessCount);
        Assert.Null(customer.LockoutEnd);
        Assert.Equal("customer-access-token", result.Value.AccessToken);
    }

    [Fact]
    public async Task login_with_unknown_email_returns_single_generic_error()
    {
        var service = CreateService();
        _customerRepository
            .Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Customer?)null);

        var result = await service.LoginAsync(new CustomerLoginRequest { Email = "nobody@example.com", Password = "whatever" });

        Assert.True(result.IsError);
        Assert.Equal("Invalid email or password.", result.FirstError.Description);
    }

    [Fact]
    public async Task login_with_wrong_password_increments_failure_counter_and_returns_generic_error()
    {
        var service = CreateService();
        var customer = SetupCustomer();

        var result = await service.LoginAsync(new CustomerLoginRequest { Email = "shopper@example.com", Password = "wrong" });

        Assert.True(result.IsError);
        Assert.Equal(1, customer.FailedAccessCount);
        Assert.Equal("Invalid email or password.", result.FirstError.Description);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task login_locks_account_after_configured_consecutive_failures()
    {
        var service = CreateService();
        var customer = SetupCustomer();

        for (var i = 0; i < CustomerAccountService.MaxFailedAccessCount; i++)
        {
            var result = await service.LoginAsync(new CustomerLoginRequest { Email = "shopper@example.com", Password = "wrong" });
            Assert.True(result.IsError);
        }

        Assert.NotNull(customer.LockoutEnd);
        var remaining = customer.LockoutEnd!.Value - DateTime.UtcNow;
        Assert.True(remaining > TimeSpan.Zero && remaining <= CustomerAccountService.LockoutDuration);
    }

    [Fact]
    public async Task login_rejects_locked_account_even_with_valid_credentials()
    {
        var service = CreateService();
        var customer = SetupCustomer();
        for (var i = 0; i < CustomerAccountService.MaxFailedAccessCount; i++)
        {
            customer.RecordFailedAccess(DateTime.UtcNow, CustomerAccountService.MaxFailedAccessCount, CustomerAccountService.LockoutDuration);
        }
        SetupValidPassword();

        var result = await service.LoginAsync(new CustomerLoginRequest { Email = "shopper@example.com", Password = "correct" });

        Assert.True(result.IsError);
        Assert.Equal("This account is temporarily locked. Please try again later.", result.FirstError.Description);
        _refreshTokenService.Verify(r => r.IssueCustomerRefreshTokenAsync(
            It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task login_after_lockout_window_elapsed_succeeds_with_valid_credentials()
    {
        var service = CreateService();
        var customer = new Customer(
            Guid.NewGuid(), "shopper@example.com", "hashed-password", "Test Shopper",
            lockoutEnd: DateTime.UtcNow.AddMinutes(-1));
        _customerRepository
            .Setup(r => r.GetByEmailAsync("shopper@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);
        SetupValidPassword();

        var result = await service.LoginAsync(new CustomerLoginRequest { Email = "shopper@example.com", Password = "correct" });

        Assert.False(result.IsError);
    }

    // ── Logout ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task logout_revokes_the_refresh_token_family()
    {
        var service = CreateService();

        await service.LogoutAsync("some-refresh-token");

        _refreshTokenService.Verify(r => r.RevokeFamilyAsync("some-refresh-token", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task logout_with_blank_token_is_a_no_op()
    {
        var service = CreateService();

        await service.LogoutAsync("  ");

        _refreshTokenService.Verify(r => r.RevokeFamilyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ── Profile ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task get_profile_returns_customer_data()
    {
        var service = CreateService();
        var customer = new Customer(Guid.NewGuid(), "shopper@example.com", "hash", "Test Shopper", phone: "555-0100");
        _customerRepository
            .Setup(r => r.GetByIdAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);

        var result = await service.GetProfileAsync(customer.Id);

        Assert.False(result.IsError);
        Assert.Equal("Test Shopper", result.Value.FullName);
        Assert.Equal("555-0100", result.Value.Phone);
    }

    [Fact]
    public async Task get_profile_for_unknown_customer_returns_not_found()
    {
        var service = CreateService();

        var result = await service.GetProfileAsync(Guid.NewGuid());

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
    }

    [Fact]
    public async Task update_profile_persists_changes()
    {
        var service = CreateService();
        var customer = new Customer(Guid.NewGuid(), "shopper@example.com", "hash", "Old Name");
        _customerRepository
            .Setup(r => r.GetByIdAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);

        var result = await service.UpdateProfileAsync(customer.Id, new CustomerProfileUpdateRequest { FullName = "  New Name  ", Phone = " 555-0200 " });

        Assert.False(result.IsError);
        Assert.Equal("New Name", result.Value.FullName);
        Assert.Equal("555-0200", result.Value.Phone);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
