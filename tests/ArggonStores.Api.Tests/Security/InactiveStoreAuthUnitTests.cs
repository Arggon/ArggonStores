using System.Security.Claims;
using ArggonStores.Api.Auth;
using ArggonStores.Application.Auth;
using ArggonStores.Application.Billing;
using Microsoft.Extensions.Options;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Configuration;
using ArggonStores.Shared.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Tests.Security;

/// <summary>#928 unit coverage: store-active cache, login gate, request gate.</summary>
public class InactiveStoreAuthUnitTests
{
    private static readonly Guid StoreId = Guid.NewGuid();

    private static Store NewStore(bool active)
    {
        var store = new Store(StoreId, "S", "A", null, null, null, null, null, null, "s928", DateTime.UtcNow);
        if (!active) store.Deactivate();
        return store;
    }

    // ── StoreActivityChecker ──────────────────────────────────────────

    [Fact]
    public async Task Checker_CachesAnswer_UntilInvalidated()
    {
        var repo = new Mock<IStoreRepository>();
        repo.Setup(r => r.GetByIdAsync(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(NewStore(active: true));
        var checker = new StoreActivityChecker(repo.Object, new MemoryCache(new MemoryCacheOptions()));

        Assert.True(await checker.IsActiveAsync(StoreId));
        Assert.True(await checker.IsActiveAsync(StoreId));
        repo.Verify(r => r.GetByIdAsync(StoreId, It.IsAny<CancellationToken>()), Times.Once);

        repo.Setup(r => r.GetByIdAsync(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync(NewStore(active: false));
        checker.Invalidate(StoreId);

        Assert.False(await checker.IsActiveAsync(StoreId));
    }

    [Fact]
    public async Task Checker_MissingStore_IsInactive()
    {
        var repo = new Mock<IStoreRepository>();
        var checker = new StoreActivityChecker(repo.Object, new MemoryCache(new MemoryCacheOptions()));

        Assert.False(await checker.IsActiveAsync(StoreId));
    }

    [Fact]
    public void Checker_TtlIsShort()
    {
        Assert.InRange(StoreActivityChecker.CacheTtl, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(60));
    }

    // ── AuthService.LoginAsync ───────────────────────────────────────

    private static (AuthService Service, Mock<IRefreshTokenService> Refresh) CreateAuth(User user, bool storeActive)
    {
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByUsernameAsync(user.Username, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(h => h.Verify("pw", It.IsAny<string>())).Returns(true);
        var tokens = new Mock<ITokenGenerator>();
        tokens.Setup(t => t.GenerateAccessToken(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<string?>())).Returns("access");
        var refresh = new Mock<IRefreshTokenService>();
        refresh.Setup(r => r.IssueRefreshTokenAsync(It.IsAny<Guid>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IssuedRefreshToken("raw", new RefreshToken()));
        var checker = new Mock<IStoreActivityChecker>();
        checker.Setup(c => c.IsActiveAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(storeActive);
        var cache = new Mock<IStoreSubscriptionAccessCache>();
        var evaluator = new Mock<IStoreAccessEvaluator>();
        var billing = Options.Create(new BillingOptions { SubscriptionsEnabled = false });
        return (new AuthService(users.Object, hasher.Object, tokens.Object, refresh.Object, checker.Object, cache.Object, evaluator.Object, billing), refresh);
    }

    private static User Staff(Guid? storeId) => new()
    {
        Id = Guid.NewGuid(),
        StoreId = storeId,
        Username = "u928",
        PasswordHash = "h",
        Role = UserRole.Manager,
        IsActive = true,
        CreatedAt = DateTime.UtcNow
    };

    [Fact]
    public async Task Login_StaffOfInactiveStore_ReturnsNullAndIssuesNoToken()
    {
        var (service, refresh) = CreateAuth(Staff(StoreId), storeActive: false);

        Assert.Null(await service.LoginAsync(new LoginRequest { Username = "u928", Password = "pw" }));
        refresh.Verify(r => r.IssueRefreshTokenAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Login_StaffOfActiveStore_Succeeds()
    {
        var (service, _) = CreateAuth(Staff(StoreId), storeActive: true);

        Assert.NotNull(await service.LoginAsync(new LoginRequest { Username = "u928", Password = "pw" }));
    }

    [Fact]
    public async Task Login_UserWithoutStore_IsNotStoreGated()
    {
        var (service, _) = CreateAuth(Staff(null), storeActive: false);

        Assert.NotNull(await service.LoginAsync(new LoginRequest { Username = "u928", Password = "pw" }));
    }

    // ── InactiveStoreTokenValidation (per-request gate) ──────────────

    private static async Task<TokenValidatedContext> RunHookAsync(IEnumerable<Claim> claims, bool storeActive)
    {
        var checker = new Mock<IStoreActivityChecker>();
        checker.Setup(c => c.IsActiveAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(storeActive);
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(checker.Object).BuildServiceProvider()
        };
        var scheme = new AuthenticationScheme(JwtBearerDefaults.AuthenticationScheme, null, typeof(JwtBearerHandler));
        var context = new TokenValidatedContext(http, scheme, new JwtBearerOptions())
        {
            Principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "jwt"))
        };
        await InactiveStoreTokenValidation.OnTokenValidated(context);
        return context;
    }

    [Fact]
    public async Task Hook_StaffTokenOfInactiveStore_FailsAuthentication()
    {
        var context = await RunHookAsync([new Claim("StoreId", StoreId.ToString())], storeActive: false);

        Assert.NotNull(context.Result);
        Assert.False(context.Result!.Succeeded);
    }

    [Fact]
    public async Task Hook_StaffTokenOfActiveStore_Passes()
    {
        var context = await RunHookAsync([new Claim("StoreId", StoreId.ToString())], storeActive: true);

        Assert.Null(context.Result);
    }

    [Fact]
    public async Task Hook_CustomerTokenWithoutStoreClaim_Passes()
    {
        var context = await RunHookAsync(
            [new Claim(CustomClaims.UserId, Guid.NewGuid().ToString()), new Claim(CustomClaims.SubjectType, CustomClaims.CustomerSubjectType)],
            storeActive: false);

        Assert.Null(context.Result);
    }
}
