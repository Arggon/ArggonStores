using ArggonStores.Application.Auth;
using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Shared.Account;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ArggonStores.Tests.Services;

public class CustomerAccountServicePrivacyTests
{
    private readonly Mock<ICustomerRepository> _customers = new();
    private readonly Mock<IOrderRepository> _orders = new();
    private readonly Mock<IStoreRepository> _stores = new();
    private readonly Mock<ICartRepository> _carts = new();
    private readonly Mock<IWithdrawalRequestRepository> _withdrawals = new();
    private readonly Mock<IPasswordHasher> _hasher = new();
    private readonly Mock<IRefreshTokenService> _refreshTokens = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    private CustomerAccountService CreateService() => new(
        _customers.Object,
        _orders.Object,
        _stores.Object,
        _carts.Object,
        _withdrawals.Object,
        _hasher.Object,
        Mock.Of<ITokenGenerator>(),
        _refreshTokens.Object,
        _unitOfWork.Object,
        Mock.Of<IPaymentService>(),
        NoOpTenantContext(),
        NullLogger<CustomerAccountService>.Instance,
        TestDataTransferConsent.Disabled,
        new RecordingDataTransferConsentRepository());

    private static ITenantContext NoOpTenantContext()
    {
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.RunAsPlatform(It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        tenant.Setup(t => t.RunAs(It.IsAny<Guid>(), It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        return tenant.Object;
    }

    private static Customer CustomerWithAddresses()
    {
        var customer = new Customer(
            Guid.NewGuid(), "shopper@example.com", "hashed-password", "Shopper Test", "555-0100");
        customer.Addresses.Add(new CustomerAddress(
            Guid.NewGuid(), customer.Id, "Casa", "Calle 1", null, "CABA", "CABA", "1000", isDefault: true));
        return customer;
    }

    private static EcommerceOrder OrderFor(Guid storeId, EcommerceOrderStatus status = EcommerceOrderStatus.Fulfilled)
    {
        var order = new EcommerceOrder(
            Guid.NewGuid(), storeId, Guid.NewGuid(), "guest-order-token",
            "Shopper Test", "shopper@example.com", "555-0100",
            FulfillmentMethod.Delivery, "Calle 1", null, "CABA", "CABA", "1000", "timbre",
            10m, 1.3m, 11.3m, DateTime.UtcNow,
            status: status,
            paymentStatus: status == EcommerceOrderStatus.Fulfilled ? PaymentStatus.Paid : PaymentStatus.Pending);
        order.Items.Add(new EcommerceOrderItem(
            Guid.NewGuid(), Guid.NewGuid(), "Manzanas", "7790001", 2.5m, 4m, 0.13m, 10m, 1.3m, 11.3m));
        return order;
    }

    [Fact]
    public async Task ExportData_includes_account_addresses_and_orders()
    {
        var customer = CustomerWithAddresses();
        var storeId = Guid.NewGuid();
        var order = OrderFor(storeId);

        _customers.Setup(c => c.GetWithAddressesAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);
        var payment = new PaymentTransaction(
            Guid.NewGuid(), storeId, order.Id, "mercadopago", 11.3m, PaymentStatus.Paid,
            DateTime.UtcNow, completedAt: DateTime.UtcNow);
        payment.RecordProviderPayment("123456789", PaymentStatus.Paid, "approved", DateTime.UtcNow);
        order.PaymentTransactions.Add(payment);

        _orders.Setup(o => o.GetByCustomerForExportAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([order]);
        _carts.Setup(c => c.GetByCustomerForExportAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _withdrawals.Setup(w => w.GetByCustomerForExportAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _refreshTokens.Setup(r => r.GetSessionsForCustomerAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _stores.Setup(s => s.GetByIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Store?)null);

        var result = await CreateService().ExportDataAsync(customer.Id);

        Assert.False(result.IsError);
        var export = result.Value;
        Assert.Equal(customer.Email, export.Account.Email);
        Assert.Equal("Shopper Test", export.Account.FullName);
        Assert.Single(export.Addresses);
        Assert.Equal("Calle 1", export.Addresses[0].Line1);
        var exportedOrder = Assert.Single(export.Orders);
        Assert.Equal(order.Id, exportedOrder.OrderId);
        Assert.Equal("Fulfilled", exportedOrder.Status);
        Assert.Equal("Calle 1", exportedOrder.ShippingAddressLine1);
        var item = Assert.Single(exportedOrder.Items);
        Assert.Equal("Manzanas", item.ProductName);
        Assert.Equal(4m, item.Quantity);
        Assert.Equal(11.3m, item.LineTotal);
        var exportedPayment = Assert.Single(exportedOrder.Payments);
        Assert.Equal("mercadopago", exportedPayment.Provider);
        Assert.Equal("123456789", exportedPayment.ProviderPaymentId);
        Assert.Equal("Paid", exportedPayment.Status);
        Assert.Equal(11.3m, exportedPayment.Amount);
        Assert.Empty(export.Carts);
        Assert.Empty(export.WithdrawalRequests);
        Assert.Empty(export.Sessions);
    }

    [Fact]
    public async Task ExportData_unknown_or_inactive_customer_is_not_found()
    {
        var result = await CreateService().ExportDataAsync(Guid.NewGuid());

        Assert.True(result.IsError);
        Assert.Equal(ErrorOr.ErrorType.NotFound, result.FirstError.Type);
    }

    [Fact]
    public async Task DeleteAccount_anonymizes_customer_orders_addresses_and_revokes_sessions()
    {
        var customer = CustomerWithAddresses();
        var order = OrderFor(Guid.NewGuid());
        var withdrawal = new OrderWithdrawalRequest(
            Guid.NewGuid(), order.StoreId, order.Id, "Shopper Test", "shopper@example.com",
            "ABCD2345", DateTime.UtcNow, TimeSpan.FromHours(48), "Cambie de opinion");

        _customers.Setup(c => c.GetWithAddressesAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);
        _orders.Setup(o => o.GetByCustomerForAnonymizationAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([order]);
        _withdrawals.Setup(w => w.GetByCustomerForAnonymizationAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([withdrawal]);
        _hasher.Setup(h => h.Verify("Secret123", "hashed-password")).Returns(true);
        _unitOfWork.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task<bool>> op, CancellationToken ct) => op(ct));
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var result = await CreateService().DeleteAccountAsync(customer.Id, new CustomerDeleteAccountRequest
        {
            Password = "Secret123",
            Confirmation = "shopper@example.com"
        });

        Assert.False(result.IsError);
        Assert.False(customer.IsActive);
        Assert.StartsWith("deleted-", customer.Email);
        Assert.Equal("Cuenta eliminada", customer.FullName);
        Assert.Null(customer.Phone);
        Assert.Null(customer.PasswordResetTokenHash);
        Assert.Null(order.CustomerId);
        Assert.Equal("Cliente eliminado", order.CustomerName);
        Assert.StartsWith("deleted-", order.CustomerEmail);
        Assert.Null(order.OrderToken);
        Assert.Null(order.ShippingAddressLine1);
        Assert.Equal("Cliente eliminado", withdrawal.BuyerName);
        Assert.StartsWith("deleted-", withdrawal.BuyerEmail);
        Assert.Null(withdrawal.Reason);
        Assert.Equal("ABCD2345", withdrawal.ClaimCode);
        _customers.Verify(c => c.RemoveAddressesAsync(customer.Id, It.IsAny<CancellationToken>()), Times.Once);
        _carts.Verify(c => c.AnonymizeCustomerCartsAsync(customer.Id, It.IsAny<CancellationToken>()), Times.Once);
        _refreshTokens.Verify(r => r.ForgetCustomerSessionsAsync(customer.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteAccount_wrong_password_is_rejected_without_mutation()
    {
        var customer = CustomerWithAddresses();
        _customers.Setup(c => c.GetWithAddressesAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);
        _hasher.Setup(h => h.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns(false);

        var result = await CreateService().DeleteAccountAsync(customer.Id, new CustomerDeleteAccountRequest
        {
            Password = "wrong",
            Confirmation = customer.Email
        });

        Assert.True(result.IsError);
        Assert.Equal(ErrorOr.ErrorType.Validation, result.FirstError.Type);
        Assert.True(customer.IsActive);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAccount_confirmation_must_match_account_email()
    {
        var customer = CustomerWithAddresses();
        _customers.Setup(c => c.GetWithAddressesAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);
        _hasher.Setup(h => h.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns(true);

        var result = await CreateService().DeleteAccountAsync(customer.Id, new CustomerDeleteAccountRequest
        {
            Password = "Secret123",
            Confirmation = "otro@example.com"
        });

        Assert.True(result.IsError);
        Assert.Equal(ErrorOr.ErrorType.Validation, result.FirstError.Type);
        Assert.True(customer.IsActive);
    }

    [Fact]
    public async Task DeleteAccount_with_orders_in_flight_is_a_conflict()
    {
        var customer = CustomerWithAddresses();
        var pending = OrderFor(Guid.NewGuid(), EcommerceOrderStatus.PendingPayment);
        _customers.Setup(c => c.GetWithAddressesAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(customer);
        _orders.Setup(o => o.GetByCustomerForAnonymizationAsync(customer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([pending]);
        _hasher.Setup(h => h.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns(true);

        var result = await CreateService().DeleteAccountAsync(customer.Id, new CustomerDeleteAccountRequest
        {
            Password = "Secret123",
            Confirmation = customer.Email
        });

        Assert.True(result.IsError);
        Assert.Equal(ErrorOr.ErrorType.Conflict, result.FirstError.Type);
        Assert.True(customer.IsActive);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
