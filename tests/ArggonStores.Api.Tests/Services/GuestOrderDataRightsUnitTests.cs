using ArggonStores.Application.Auth;
using ArggonStores.Application.Payments;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Shared.Account;
using ArggonStores.Tests.Common;
using ErrorOr;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ArggonStores.Tests.Services;

public class GuestOrderDataRightsUnitTests
{
    private readonly Mock<ICustomerRepository> _customers = new();
    private readonly Mock<IOrderRepository> _orders = new();
    private readonly Mock<IStoreRepository> _stores = new();
    private readonly Mock<ICartRepository> _carts = new();
    private readonly Mock<IWithdrawalRequestRepository> _withdrawals = new();
    private readonly Mock<IPasswordHasher> _hasher = new();
    private readonly Mock<IRefreshTokenService> _refreshTokens = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly RecordingDataTransferConsentRepository _consents = new();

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
        _consents);

    private static ITenantContext NoOpTenantContext()
    {
        var tenant = new Mock<ITenantContext>();
        tenant.Setup(t => t.RunAsPlatform(It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        tenant.Setup(t => t.RunAs(It.IsAny<Guid>(), It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        return tenant.Object;
    }

    private static EcommerceOrder GuestOrderFor(
        Guid storeId,
        EcommerceOrderStatus status = EcommerceOrderStatus.Fulfilled,
        string email = "guest@example.com")
    {
        var now = DateTime.UtcNow;
        var order = new EcommerceOrder(
            Guid.NewGuid(), storeId, Guid.NewGuid(), "guest-order-token",
            "Guest Buyer", email, "555-0199",
            FulfillmentMethod.Delivery, "Calle Invitado 42", "Piso 2", "CABA", "CABA", "1425", "Sin timbre",
            100m, 21m, 121m, now,
            status: status,
            paymentStatus: status is EcommerceOrderStatus.Paid or EcommerceOrderStatus.Fulfilled ? PaymentStatus.Paid : PaymentStatus.Pending,
            paidAt: status is EcommerceOrderStatus.Paid or EcommerceOrderStatus.Fulfilled ? now : null,
            fulfilledAt: status == EcommerceOrderStatus.Fulfilled ? now : null);
        order.Items.Add(new EcommerceOrderItem(
            Guid.NewGuid(), Guid.NewGuid(), "Café Molido", "7790009", 50m, 2m, 0.21m, 100m, 21m, 121m));
        var payment = new PaymentTransaction(
            Guid.NewGuid(), storeId, order.Id, "mercadopago", 121m, PaymentStatus.Paid, now, completedAt: now);
        payment.RecordProviderPayment("987654321", PaymentStatus.Paid, "approved", now);
        order.PaymentTransactions.Add(payment);
        return order;
    }

    [Fact]
    public async Task ExportGuestOrderData_verified_guest_order_returns_buyer_order_withdrawals_and_consents()
    {
        var storeId = Guid.NewGuid();
        var order = GuestOrderFor(storeId, email: "Guest.Buyer@Example.COM");
        var withdrawal = new OrderWithdrawalRequest(
            Guid.NewGuid(), storeId, order.Id, "Guest Buyer", "guest.buyer@example.com",
            "WXYZ1234", DateTime.UtcNow, TimeSpan.FromHours(48), "Arrepentimiento");
        _consents.Seeded.Add(DataTransferConsent.ForOrder(
            order.Id, storeId, null, "Hostinger International Ltd.", "Brasil", "2026-12-11",
            new string('a', 64), "es-AR", DateTime.UtcNow, "198.51.100.10", "guest-ua/1.0"));

        _orders.Setup(o => o.GetByIdForGuestExportAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        _withdrawals.Setup(w => w.GetByOrderForExportAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([withdrawal]);
        _stores.Setup(s => s.GetByIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Store(storeId, "Tienda Guest", "Dir 1", null, null, null, null, null, null, "tienda-guest", DateTime.UtcNow));

        var result = await CreateService().ExportGuestOrderDataAsync(new GuestOrderDataRequest
        {
            OrderId = order.Id,
            Email = "  guest.buyer@example.com  "
        });

        Assert.False(result.IsError);
        var export = result.Value;
        Assert.Equal("arggonstores.guest-order-data-export.v1", export.SchemaVersion);
        Assert.Equal("Guest Buyer", export.Buyer.FullName);
        Assert.Equal("Guest.Buyer@Example.COM", export.Buyer.Email);
        Assert.Equal("555-0199", export.Buyer.Phone);
        var exportedOrder = Assert.Single(export.Orders);
        Assert.Equal(order.Id, exportedOrder.OrderId);
        Assert.Equal("Tienda Guest", exportedOrder.StoreName);
        Assert.Equal(121m, exportedOrder.Total);
        Assert.Single(exportedOrder.Items);
        Assert.Single(exportedOrder.Payments);
        var exportedWithdrawal = Assert.Single(export.WithdrawalRequests);
        Assert.Equal("WXYZ1234", exportedWithdrawal.ClaimCode);
        var exportedConsent = Assert.Single(export.DataTransferConsents);
        Assert.Equal("Order", exportedConsent.SubjectKind);
        Assert.Equal(order.Id, exportedConsent.OrderId);
    }

    [Fact]
    public async Task ExportGuestOrderData_account_owned_order_returns_not_found()
    {
        var order = GuestOrderFor(Guid.NewGuid());
        order.SetCustomer(Guid.NewGuid());
        _orders.Setup(o => o.GetByIdForGuestExportAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);

        var result = await CreateService().ExportGuestOrderDataAsync(new GuestOrderDataRequest
        {
            OrderId = order.Id,
            Email = order.CustomerEmail
        });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
    }

    [Fact]
    public async Task ExportGuestOrderData_unknown_or_mismatched_email_returns_identical_not_found()
    {
        var order = GuestOrderFor(Guid.NewGuid());
        _orders.Setup(o => o.GetByIdForGuestExportAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);

        var wrongEmail = await CreateService().ExportGuestOrderDataAsync(new GuestOrderDataRequest
        {
            OrderId = order.Id,
            Email = "other@example.com"
        });
        var missingOrder = await CreateService().ExportGuestOrderDataAsync(new GuestOrderDataRequest
        {
            OrderId = Guid.NewGuid(),
            Email = "other@example.com"
        });

        Assert.True(wrongEmail.IsError);
        Assert.True(missingOrder.IsError);
        Assert.Equal(ErrorType.NotFound, wrongEmail.FirstError.Type);
        Assert.Equal(ErrorType.NotFound, missingOrder.FirstError.Type);
        Assert.Equal(missingOrder.FirstError.Code, wrongEmail.FirstError.Code);
        Assert.Equal(missingOrder.FirstError.Description, wrongEmail.FirstError.Description);
    }

    [Fact]
    public async Task AnonymizeGuestOrder_fulfilled_order_anonymizes_order_and_withdrawals_and_removes_consents()
    {
        var storeId = Guid.NewGuid();
        var order = GuestOrderFor(storeId, EcommerceOrderStatus.Fulfilled);
        var withdrawal = new OrderWithdrawalRequest(
            Guid.NewGuid(), storeId, order.Id, "Guest Buyer", order.CustomerEmail,
            "WXYZ1234", DateTime.UtcNow, TimeSpan.FromHours(48), "Arrepentimiento");
        _consents.Seeded.Add(DataTransferConsent.ForOrder(
            order.Id, storeId, null, "Hostinger International Ltd.", "Brasil", "2026-12-11",
            new string('a', 64), "es-AR", DateTime.UtcNow, "198.51.100.10", "guest-ua/1.0"));

        _orders.Setup(o => o.GetByIdForGuestAnonymizationAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        _withdrawals.Setup(w => w.GetByOrderForAnonymizationAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([withdrawal]);
        _unitOfWork.Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task<bool>> op, CancellationToken ct) => op(ct));
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var result = await CreateService().AnonymizeGuestOrderAsync(new GuestOrderDataRequest
        {
            OrderId = order.Id,
            Email = "  GUEST@EXAMPLE.COM "
        });

        Assert.False(result.IsError);
        Assert.Null(order.CustomerId);
        Assert.Equal("Cliente eliminado", order.CustomerName);
        Assert.StartsWith("deleted-", order.CustomerEmail);
        Assert.EndsWith("@deleted.arggonstores.invalid", order.CustomerEmail);
        Assert.Null(order.CustomerPhone);
        Assert.Null(order.ShippingAddressLine1);
        Assert.Null(order.Notes);
        Assert.Null(order.OrderToken);
        Assert.Equal(100m, order.SubTotal);
        Assert.Equal(21m, order.TaxTotal);
        Assert.Equal(121m, order.Total);
        Assert.Equal(EcommerceOrderStatus.Fulfilled, order.Status);
        Assert.Equal("Cliente eliminado", withdrawal.BuyerName);
        Assert.StartsWith("deleted-", withdrawal.BuyerEmail);
        Assert.Null(withdrawal.Reason);
        Assert.Equal("WXYZ1234", withdrawal.ClaimCode);
        Assert.Contains(order.Id, _consents.RemovedForOrderIds);
        Assert.Empty(_consents.Seeded);
    }

    [Theory]
    [InlineData(EcommerceOrderStatus.PendingPayment)]
    [InlineData(EcommerceOrderStatus.Paid)]
    public async Task AnonymizeGuestOrder_in_progress_returns_conflict_without_mutation(EcommerceOrderStatus status)
    {
        var order = GuestOrderFor(Guid.NewGuid(), status);
        _orders.Setup(o => o.GetByIdForGuestAnonymizationAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);

        var result = await CreateService().AnonymizeGuestOrderAsync(new GuestOrderDataRequest
        {
            OrderId = order.Id,
            Email = order.CustomerEmail
        });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Conflict, result.FirstError.Type);
        Assert.Equal("Guest Buyer", order.CustomerName);
        Assert.Equal("guest@example.com", order.CustomerEmail);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnonymizeGuestOrder_account_owned_order_returns_not_found_without_mutation()
    {
        var order = GuestOrderFor(Guid.NewGuid(), EcommerceOrderStatus.Fulfilled);
        order.SetCustomer(Guid.NewGuid());
        _orders.Setup(o => o.GetByIdForGuestAnonymizationAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);

        var result = await CreateService().AnonymizeGuestOrderAsync(new GuestOrderDataRequest
        {
            OrderId = order.Id,
            Email = order.CustomerEmail
        });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
        Assert.Equal("Guest Buyer", order.CustomerName);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnonymizeGuestOrder_already_anonymized_order_returns_not_found()
    {
        var order = GuestOrderFor(Guid.NewGuid(), EcommerceOrderStatus.Fulfilled);
        order.AnonymizeCustomerData();
        _orders.Setup(o => o.GetByIdForGuestAnonymizationAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);

        var result = await CreateService().AnonymizeGuestOrderAsync(new GuestOrderDataRequest
        {
            OrderId = order.Id,
            Email = order.CustomerEmail
        });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
