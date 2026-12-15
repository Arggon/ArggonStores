using ArggonStores.Application.Orders;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Shared.Store;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Services;

public class WithdrawalServiceUnitTests
{
    private readonly Mock<IOrderRepository> _orders = new();
    private readonly Mock<IWithdrawalRequestRepository> _withdrawals = new();
    private readonly Mock<IStoreRepository> _stores = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ITenantContext> _tenant = new();
    private readonly WithdrawalOptions _options = new();

    public WithdrawalServiceUnitTests()
    {
        _tenant.Setup(t => t.RunAsPlatform(It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        _tenant.Setup(t => t.RunAs(It.IsAny<Guid>(), It.IsAny<string>())).Returns(Mock.Of<IDisposable>());
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
    }

    private WithdrawalService CreateService() => new(
        _orders.Object,
        _withdrawals.Object,
        _stores.Object,
        _tenant.Object,
        _unitOfWork.Object,
        Options.Create(_options),
        NullLogger<WithdrawalService>.Instance);

    private static Store StoreFor(Guid storeId) => new(
        storeId, "Tienda Test", "Calle 1", "555", "tienda@test.com", null, null, null, null,
        "tienda-test", DateTime.UtcNow.AddDays(-30));

    private static EcommerceOrder Order(
        Guid storeId,
        EcommerceOrderStatus status = EcommerceOrderStatus.Paid,
        DateTime? paidAt = null,
        string email = "buyer@test.com",
        DateTime? createdAt = null,
        DateTime? updatedAt = null,
        DateTime? fulfilledAt = null)
    {
        var created = createdAt ?? DateTime.UtcNow.AddDays(-2);
        var paid = paidAt ?? created;
        return new EcommerceOrder(
            Guid.NewGuid(), storeId, Guid.NewGuid(), "guest-token",
            "Buyer Test", email, "555",
            FulfillmentMethod.Delivery, "Calle 1", null, "CABA", "CABA", "1000", null,
            10m, 1.3m, 11.3m, created,
            status: status,
            paymentStatus: status == EcommerceOrderStatus.PendingPayment
                ? PaymentStatus.Pending
                : PaymentStatus.Paid,
            paidAt: status == EcommerceOrderStatus.PendingPayment ? null : paid,
            updatedAt: updatedAt ?? created,
            fulfilledAt: fulfilledAt);
    }

    private void SetupOrder(EcommerceOrder order)
    {
        _orders.Setup(o => o.GetByIdForWithdrawalAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        _stores.Setup(s => s.GetByIdAsync(order.StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(StoreFor(order.StoreId));
    }

    [Fact]
    public async Task Create_returns_claim_code_and_notifies_merchant()
    {
        var order = Order(Guid.NewGuid());
        SetupOrder(order);
        _withdrawals.Setup(w => w.GetOpenByOrderAsync(order.StoreId, order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((OrderWithdrawalRequest?)null);
        _withdrawals.Setup(w => w.ClaimCodeExistsAsync(order.StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await CreateService().CreateAsync(new WithdrawalRequestCreateRequest
        {
            OrderId = order.Id,
            Email = "BUYER@test.com",
            Name = "Buyer Test",
            Reason = "No era lo que esperaba"
        });

        Assert.False(result.IsError);
        Assert.Equal(8, result.Value.ClaimCode.Length);
        Assert.Equal("MerchantNotified", result.Value.Status);
        Assert.Equal("Tienda Test", result.Value.StoreName);
        _withdrawals.Verify(w => w.AddAsync(
            It.Is<OrderWithdrawalRequest>(r => r.OrderId == order.Id
                && r.BuyerEmail == "buyer@test.com"
                && r.ClaimCode == result.Value.ClaimCode),
            It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_unknown_order_or_wrong_email_is_indistinguishable_not_found()
    {
        var order = Order(Guid.NewGuid());
        SetupOrder(order);

        var wrongEmail = await CreateService().CreateAsync(new WithdrawalRequestCreateRequest
        {
            OrderId = order.Id,
            Email = "someone-else@test.com"
        });

        var unknownOrder = await CreateService().CreateAsync(new WithdrawalRequestCreateRequest
        {
            OrderId = Guid.NewGuid(),
            Email = "buyer@test.com"
        });

        Assert.True(wrongEmail.IsError);
        Assert.True(unknownOrder.IsError);
        Assert.Equal(ErrorOr.ErrorType.NotFound, wrongEmail.FirstError.Type);
        Assert.Equal(ErrorOr.ErrorType.NotFound, unknownOrder.FirstError.Type);
        _withdrawals.Verify(w => w.AddAsync(It.IsAny<OrderWithdrawalRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_outside_the_ten_day_window_is_rejected()
    {
        var fifteenDaysAgo = DateTime.UtcNow.AddDays(-15);
        var order = Order(
            Guid.NewGuid(),
            EcommerceOrderStatus.Fulfilled,
            paidAt: fifteenDaysAgo,
            createdAt: fifteenDaysAgo,
            updatedAt: fifteenDaysAgo,
            fulfilledAt: fifteenDaysAgo);
        SetupOrder(order);

        var result = await CreateService().CreateAsync(new WithdrawalRequestCreateRequest
        {
            OrderId = order.Id,
            Email = order.CustomerEmail
        });

        Assert.True(result.IsError);
        Assert.Equal(ErrorOr.ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Withdrawal.OutOfWindow", result.FirstError.Code);
        _withdrawals.Verify(w => w.AddAsync(It.IsAny<OrderWithdrawalRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_late_delivery_inside_window_is_accepted()
    {
        var paidAt = DateTime.UtcNow.AddDays(-20);
        var fulfilledAt = DateTime.UtcNow.AddDays(-3);
        var order = Order(
            Guid.NewGuid(),
            EcommerceOrderStatus.Fulfilled,
            paidAt: paidAt,
            createdAt: paidAt,
            updatedAt: fulfilledAt,
            fulfilledAt: fulfilledAt);
        SetupOrder(order);
        _withdrawals.Setup(w => w.GetOpenByOrderAsync(order.StoreId, order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((OrderWithdrawalRequest?)null);
        _withdrawals.Setup(w => w.ClaimCodeExistsAsync(order.StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await CreateService().CreateAsync(new WithdrawalRequestCreateRequest
        {
            OrderId = order.Id,
            Email = order.CustomerEmail
        });

        Assert.False(result.IsError);
        Assert.Equal("MerchantNotified", result.Value.Status);
        _withdrawals.Verify(w => w.AddAsync(It.IsAny<OrderWithdrawalRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_late_delivery_past_window_is_rejected()
    {
        var paidAt = DateTime.UtcNow.AddDays(-20);
        var fulfilledAt = DateTime.UtcNow.AddDays(-11);
        var order = Order(
            Guid.NewGuid(),
            EcommerceOrderStatus.Fulfilled,
            paidAt: paidAt,
            createdAt: paidAt,
            updatedAt: fulfilledAt,
            fulfilledAt: fulfilledAt);
        SetupOrder(order);

        var result = await CreateService().CreateAsync(new WithdrawalRequestCreateRequest
        {
            OrderId = order.Id,
            Email = order.CustomerEmail
        });

        Assert.True(result.IsError);
        Assert.Equal(ErrorOr.ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Withdrawal.OutOfWindow", result.FirstError.Code);
        _withdrawals.Verify(w => w.AddAsync(It.IsAny<OrderWithdrawalRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_paid_and_never_fulfilled_after_ten_days_is_accepted()
    {
        var paidAt = DateTime.UtcNow.AddDays(-30);
        var order = Order(
            Guid.NewGuid(),
            EcommerceOrderStatus.Paid,
            paidAt: paidAt,
            createdAt: paidAt,
            updatedAt: paidAt,
            fulfilledAt: null);
        SetupOrder(order);
        _withdrawals.Setup(w => w.GetOpenByOrderAsync(order.StoreId, order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((OrderWithdrawalRequest?)null);
        _withdrawals.Setup(w => w.ClaimCodeExistsAsync(order.StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await CreateService().CreateAsync(new WithdrawalRequestCreateRequest
        {
            OrderId = order.Id,
            Email = order.CustomerEmail
        });

        Assert.False(result.IsError);
        Assert.Equal("MerchantNotified", result.Value.Status);
        _withdrawals.Verify(w => w.AddAsync(It.IsAny<OrderWithdrawalRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_legacy_fulfilled_without_fulfilled_at_falls_back_to_updated_at()
    {
        var paidAt = DateTime.UtcNow.AddDays(-20);
        var updatedAtInside = DateTime.UtcNow.AddDays(-3);
        var insideOrder = Order(
            Guid.NewGuid(),
            EcommerceOrderStatus.Fulfilled,
            paidAt: paidAt,
            createdAt: paidAt,
            updatedAt: updatedAtInside,
            fulfilledAt: null);
        SetupOrder(insideOrder);
        _withdrawals.Setup(w => w.GetOpenByOrderAsync(insideOrder.StoreId, insideOrder.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((OrderWithdrawalRequest?)null);
        _withdrawals.Setup(w => w.ClaimCodeExistsAsync(insideOrder.StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var insideResult = await CreateService().CreateAsync(new WithdrawalRequestCreateRequest
        {
            OrderId = insideOrder.Id,
            Email = insideOrder.CustomerEmail
        });

        Assert.False(insideResult.IsError);

        var updatedAtExpired = DateTime.UtcNow.AddDays(-11);
        var expiredOrder = Order(
            Guid.NewGuid(),
            EcommerceOrderStatus.Fulfilled,
            paidAt: paidAt,
            createdAt: paidAt,
            updatedAt: updatedAtExpired,
            fulfilledAt: null);
        SetupOrder(expiredOrder);

        var expiredResult = await CreateService().CreateAsync(new WithdrawalRequestCreateRequest
        {
            OrderId = expiredOrder.Id,
            Email = expiredOrder.CustomerEmail
        });

        Assert.True(expiredResult.IsError);
        Assert.Equal("Withdrawal.OutOfWindow", expiredResult.FirstError.Code);
    }

    [Fact]
    public async Task Create_when_paid_at_is_later_than_fulfilled_at_takes_the_later_date()
    {
        var createdAt = DateTime.UtcNow.AddDays(-20);
        var fulfilledAt = DateTime.UtcNow.AddDays(-15);
        var paidAt = DateTime.UtcNow.AddDays(-3);
        var order = Order(
            Guid.NewGuid(),
            EcommerceOrderStatus.Fulfilled,
            paidAt: paidAt,
            createdAt: createdAt,
            updatedAt: fulfilledAt,
            fulfilledAt: fulfilledAt);
        SetupOrder(order);
        _withdrawals.Setup(w => w.GetOpenByOrderAsync(order.StoreId, order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((OrderWithdrawalRequest?)null);
        _withdrawals.Setup(w => w.ClaimCodeExistsAsync(order.StoreId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await CreateService().CreateAsync(new WithdrawalRequestCreateRequest
        {
            OrderId = order.Id,
            Email = order.CustomerEmail
        });

        Assert.False(result.IsError);
        Assert.Equal("MerchantNotified", result.Value.Status);
        _withdrawals.Verify(w => w.AddAsync(It.IsAny<OrderWithdrawalRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_unpaid_order_is_rejected()
    {
        var order = Order(Guid.NewGuid(), EcommerceOrderStatus.PendingPayment);
        SetupOrder(order);

        var result = await CreateService().CreateAsync(new WithdrawalRequestCreateRequest
        {
            OrderId = order.Id,
            Email = order.CustomerEmail
        });

        Assert.True(result.IsError);
        Assert.Equal(ErrorOr.ErrorType.Validation, result.FirstError.Type);
    }

    [Fact]
    public async Task Create_with_an_open_request_is_idempotent()
    {
        var order = Order(Guid.NewGuid());
        SetupOrder(order);
        var existing = new OrderWithdrawalRequest(
            Guid.NewGuid(), order.StoreId, order.Id, "Buyer Test", order.CustomerEmail,
            "ABCD2345", DateTime.UtcNow.AddHours(-1), TimeSpan.FromHours(72));
        _withdrawals.Setup(w => w.GetOpenByOrderAsync(order.StoreId, order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await CreateService().CreateAsync(new WithdrawalRequestCreateRequest
        {
            OrderId = order.Id,
            Email = order.CustomerEmail
        });

        Assert.False(result.IsError);
        Assert.Equal("ABCD2345", result.Value.ClaimCode);
        _withdrawals.Verify(w => w.AddAsync(It.IsAny<OrderWithdrawalRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Reject_requires_a_reason()
    {
        var storeId = Guid.NewGuid();
        var withdrawal = new OrderWithdrawalRequest(
            Guid.NewGuid(), storeId, Guid.NewGuid(), "Buyer", "buyer@test.com",
            "ABCD2345", DateTime.UtcNow, TimeSpan.FromHours(72));
        _withdrawals.Setup(w => w.GetByIdForStoreAsync(storeId, withdrawal.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(withdrawal);

        var result = await CreateService().RejectAsync(storeId, withdrawal.Id, new WithdrawalRejectRequest());

        Assert.True(result.IsError);
        Assert.Equal(ErrorOr.ErrorType.Validation, result.FirstError.Type);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Accept_moves_the_request_to_accepted()
    {
        var storeId = Guid.NewGuid();
        var withdrawal = new OrderWithdrawalRequest(
            Guid.NewGuid(), storeId, Guid.NewGuid(), "Buyer", "buyer@test.com",
            "ABCD2345", DateTime.UtcNow, TimeSpan.FromHours(72));
        _withdrawals.Setup(w => w.GetByIdForStoreAsync(storeId, withdrawal.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(withdrawal);

        var result = await CreateService().AcceptAsync(storeId, withdrawal.Id);

        Assert.False(result.IsError);
        Assert.Equal("Accepted", result.Value.Status);
    }

    [Fact]
    public async Task MarkRefunded_defaults_to_the_order_total()
    {
        var storeId = Guid.NewGuid();
        var order = Order(storeId);
        var withdrawal = new OrderWithdrawalRequest(
            Guid.NewGuid(), storeId, order.Id, "Buyer", order.CustomerEmail,
            "ABCD2345", DateTime.UtcNow, TimeSpan.FromHours(72));
        _withdrawals.Setup(w => w.GetByIdForStoreAsync(storeId, withdrawal.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(withdrawal);
        _orders.Setup(o => o.GetByIdForWithdrawalAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);

        var result = await CreateService().MarkRefundedAsync(storeId, withdrawal.Id, new WithdrawalRefundedRequest());

        Assert.False(result.IsError);
        Assert.Equal("Refunded", result.Value.Status);
        Assert.Equal(order.Total, result.Value.RefundedAmount);
    }

    [Fact]
    public async Task GetPublicStatus_flags_overdue_requests_and_exposes_merchant_legal_id()
    {
        var storeId = Guid.NewGuid();
        var order = Order(storeId);
        _orders.Setup(o => o.GetByIdForWithdrawalAsync(order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        _stores.Setup(s => s.GetByIdAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Store(
                storeId, "Tienda Test", "Calle 1", "555", "tienda@test.com", null, null, null, null,
                "tienda-test", DateTime.UtcNow.AddDays(-30)));
        var withdrawal = new OrderWithdrawalRequest(
            Guid.NewGuid(), storeId, order.Id, "Buyer", order.CustomerEmail,
            "ABCD2345", DateTime.UtcNow.AddHours(-100), TimeSpan.FromHours(72));
        _withdrawals.Setup(w => w.GetOpenByOrderAsync(storeId, order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(withdrawal);

        var result = await CreateService().GetPublicStatusAsync(order.Id, "ABCD2345");

        Assert.False(result.IsError);
        Assert.True(result.Value.IsOverdue);
        Assert.Equal("Tienda Test", result.Value.StoreName);
        Assert.Equal("Calle 1", result.Value.MerchantAddress);
        Assert.Equal("555", result.Value.MerchantPhone);
    }

    [Fact]
    public async Task GetPublicStatus_requires_the_matching_claim_code()
    {
        var order = Order(Guid.NewGuid());
        SetupOrder(order);
        var withdrawal = new OrderWithdrawalRequest(
            Guid.NewGuid(), order.StoreId, order.Id, "Buyer", order.CustomerEmail,
            "ABCD2345", DateTime.UtcNow.AddMinutes(-5), TimeSpan.FromHours(72));
        _withdrawals.Setup(w => w.GetOpenByOrderAsync(order.StoreId, order.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(withdrawal);

        var wrong = await CreateService().GetPublicStatusAsync(order.Id, "ZZZZ9999");
        var right = await CreateService().GetPublicStatusAsync(order.Id, "abcd2345");

        Assert.True(wrong.IsError);
        Assert.Equal(ErrorOr.ErrorType.NotFound, wrong.FirstError.Type);
        Assert.False(right.IsError);
        Assert.Equal("Requested", right.Value.Status);
    }

    [Fact]
    public async Task Create_when_the_channel_is_disabled_returns_not_found_without_looking_up_orders()
    {
        _options.WithdrawalRequestsEnabled = false;

        var result = await CreateService().CreateAsync(new WithdrawalRequestCreateRequest
        {
            OrderId = Guid.NewGuid(),
            Email = "buyer@test.com"
        });

        Assert.True(result.IsError);
        Assert.Equal(ErrorOr.ErrorType.NotFound, result.FirstError.Type);
        _orders.Verify(o => o.GetByIdForWithdrawalAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        _withdrawals.Verify(w => w.AddAsync(It.IsAny<OrderWithdrawalRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetPublicStatus_when_the_channel_is_disabled_returns_not_found()
    {
        _options.WithdrawalRequestsEnabled = false;

        var result = await CreateService().GetPublicStatusAsync(Guid.NewGuid(), "ABCD2345");

        Assert.True(result.IsError);
        Assert.Equal(ErrorOr.ErrorType.NotFound, result.FirstError.Type);
    }
}
