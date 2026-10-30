using ArggonStores.Application.Auth;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Auth;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Billing;

/// <summary>T-auth-1: cashier login denied when CanStaffCashierLogin is false.</summary>
public class CashierAccessAuthTests
{
    private static readonly Guid StoreId = Guid.Parse("9732a001-0000-4000-8000-000000000001");

    [Fact]
    public async Task T_auth_1_EnsureCashierLoginAllowed_ThrowsCashierAccessDenied_WhenCapsBlock()
    {
        var users = new Mock<IUserRepository>();
        var hasher = new Mock<IPasswordHasher>();
        var tokens = new Mock<ITokenGenerator>();
        var refresh = new Mock<IRefreshTokenService>();
        var activity = new Mock<IStoreActivityChecker>();
        activity.Setup(c => c.IsActiveAsync(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var cache = new Mock<IStoreSubscriptionAccessCache>();
        cache.Setup(c => c.GetAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(StoreSubscriptionView.FromRaw(
                SubscriptionStatus.Suspended, null, null, DateTime.UtcNow));

        var evaluator = new Mock<IStoreAccessEvaluator>();
        evaluator.Setup(e => e.Evaluate(It.IsAny<StoreSubscriptionView>(), It.IsAny<DateTime>()))
            .Returns(StoreAccessCapabilities.BillingSupportExportOnly());

        var billing = Options.Create(new BillingOptions { SubscriptionsEnabled = true });
        var service = new AuthService(
            users.Object, hasher.Object, tokens.Object, refresh.Object,
            activity.Object, cache.Object, evaluator.Object, billing);

        var ex = await Assert.ThrowsAsync<StoreAccessDeniedException>(
            () => service.EnsureCashierLoginAllowedAsync(StoreId));
        Assert.Equal("cashier_access_denied", ex.Code);
    }

    [Fact]
    public async Task T_auth_1_Login_Cashier_PropagatesCashierAccessDenied()
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            Username = "cash973",
            PasswordHash = "h",
            Role = UserRole.Cashier,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        };
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByUsernameAsync("cash973", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(h => h.Verify("pw", It.IsAny<string>())).Returns(true);
        var tokens = new Mock<ITokenGenerator>();
        var refresh = new Mock<IRefreshTokenService>();
        var activity = new Mock<IStoreActivityChecker>();
        activity.Setup(c => c.IsActiveAsync(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var cache = new Mock<IStoreSubscriptionAccessCache>();
        cache.Setup(c => c.GetAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(StoreSubscriptionView.FromRaw(
                SubscriptionStatus.ReadOnly, null, null, DateTime.UtcNow));
        var evaluator = new Mock<IStoreAccessEvaluator>();
        evaluator.Setup(e => e.Evaluate(It.IsAny<StoreSubscriptionView>(), It.IsAny<DateTime>()))
            .Returns(StoreAccessCapabilities.ReadOnlyCaps());
        var billing = Options.Create(new BillingOptions { SubscriptionsEnabled = true });
        var service = new AuthService(
            users.Object, hasher.Object, tokens.Object, refresh.Object,
            activity.Object, cache.Object, evaluator.Object, billing);

        var ex = await Assert.ThrowsAsync<StoreAccessDeniedException>(
            () => service.LoginAsync(new LoginRequest { Username = "cash973", Password = "pw" }));
        Assert.Equal("cashier_access_denied", ex.Code);
        refresh.Verify(
            r => r.IssueRefreshTokenAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
