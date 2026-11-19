using ArggonStores.Application.Auth;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ErrorOr;
using Moq;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Unit tests for the customer address-book rules owned by <see cref="CustomerAccountService"/>
/// (openspec add-customer-checkout-profile, review fixes F1/F4/F8): the one-default
/// invariant, the forced default for the first saved address, and the per-customer
/// address cap. The service is the single home of these invariants — the two-phase save
/// required by the unique filtered index cannot live on the Customer aggregate.
/// </summary>
public class CustomerAddressBookUnitTests
{
    private static readonly Guid CustomerId = Guid.NewGuid();

    private readonly Mock<ICustomerRepository> _customerRepository = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    private CustomerAccountService CreateService()
    {
        // Pass-through for the unit of work's transaction wrapper so the in-memory
        // mutations inside the callback are observable in the assertions.
        SetupTransactionPassthrough<CustomerAddress>();
        SetupTransactionPassthrough<Success>();

        return new CustomerAccountService(
            _customerRepository.Object,
            Mock.Of<IOrderRepository>(),
            Mock.Of<IStoreRepository>(),
            Mock.Of<ICartRepository>(),
            Mock.Of<IPasswordHasher>(),
            Mock.Of<ITokenGenerator>(),
            Mock.Of<IRefreshTokenService>(),
            _unitOfWork.Object,
            Mock.Of<ArggonStores.Application.Payments.IPaymentService>(),
            CreateNoOpTenantContext(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<CustomerAccountService>.Instance);
    }

    private static ITenantContext CreateNoOpTenantContext()
    {
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.RunAs(It.IsAny<Guid>(), It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        tenant.Setup(t => t.RunAsPlatform(It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        return tenant.Object;
    }

    private void SetupTransactionPassthrough<T>()
    {
        _unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<T>>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task<T>> operation, CancellationToken ct) => operation(ct));
    }

    private void SetupCustomer(params CustomerAddress[] addresses)
    {
        var customer = new Customer(CustomerId, "shopper@example.com", "hash", "Test Shopper");
        foreach (var address in addresses)
        {
            customer.Addresses.Add(address);
        }

        _customerRepository
            .Setup(r => r.GetWithAddressesAsync(CustomerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);
    }

    private static CustomerAddress SavedAddress(
        bool isDefault = false,
        string label = "Casa") => new(
            Guid.NewGuid(),
            CustomerId,
            label,
            "Av Siempre Viva 123",
            null,
            "Lima",
            "Lima",
            "15001",
            isDefault);

    private static CustomerAddressRequest Request(bool isDefault = false, string label = "Nueva") => new()
    {
        Label = label,
        Line1 = "Av Nueva 1",
        City = "Lima",
        StateOrProvince = "Lima",
        PostalCode = "15002",
        IsDefault = isDefault
    };

    [Fact]
    public async Task create_with_default_clears_the_previous_default()
    {
        var service = CreateService();
        var oldDefault = SavedAddress(isDefault: true, label: "Vieja");
        SetupCustomer(oldDefault);

        var result = await service.CreateAddressAsync(CustomerId, Request(isDefault: true));

        Assert.False(result.IsError);
        Assert.False(oldDefault.IsDefault);
        Assert.True(result.Value.IsDefault);
        _customerRepository.Verify(
            r => r.AddAddressAsync(It.Is<CustomerAddress>(a => a.IsDefault), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task create_first_address_is_forced_to_default_even_when_not_requested()
    {
        var service = CreateService();
        SetupCustomer();

        var result = await service.CreateAddressAsync(CustomerId, Request(isDefault: false));

        Assert.False(result.IsError);
        Assert.True(result.Value.IsDefault);
    }

    [Fact]
    public async Task create_non_default_address_preserves_the_existing_default()
    {
        var service = CreateService();
        var defaultAddress = SavedAddress(isDefault: true, label: "Casa");
        SetupCustomer(defaultAddress);

        var result = await service.CreateAddressAsync(CustomerId, Request(isDefault: false));

        Assert.False(result.IsError);
        Assert.True(defaultAddress.IsDefault);
        Assert.False(result.Value.IsDefault);
    }

    [Fact]
    public async Task set_default_switches_the_default_and_clears_the_previous_one()
    {
        var service = CreateService();
        var first = SavedAddress(isDefault: true, label: "Casa");
        var second = SavedAddress(label: "Playa");
        SetupCustomer(first, second);

        var result = await service.SetDefaultAddressAsync(CustomerId, second.Id);

        Assert.False(result.IsError);
        Assert.False(first.IsDefault);
        Assert.True(second.IsDefault);
    }

    [Fact]
    public async Task create_rejects_when_the_address_cap_is_reached()
    {
        var service = CreateService();
        var full = Enumerable.Range(0, CustomerAccountService.MaxSavedAddresses)
            .Select(_ => SavedAddress())
            .ToArray();
        SetupCustomer(full);

        var result = await service.CreateAddressAsync(CustomerId, Request());

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        _customerRepository.Verify(
            r => r.AddAddressAsync(It.IsAny<CustomerAddress>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task create_runs_inside_a_single_transaction()
    {
        var service = CreateService();
        SetupCustomer();

        await service.CreateAddressAsync(CustomerId, Request(isDefault: true));

        _unitOfWork.Verify(
            u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<CustomerAddress>>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
