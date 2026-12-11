using ArggonStores.Application.Auth;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Legal;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Configuration;
using Microsoft.Extensions.Options;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;
using ArggonStores.Infrastructure.Auth;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.Controllers;

public class StoreServiceTests : IClassFixture<PostgreSqlDatabaseFixture<StoreServiceTests>>
{
    private readonly PostgreSqlDatabaseFixture<StoreServiceTests> _fixture;

    public StoreServiceTests(PostgreSqlDatabaseFixture<StoreServiceTests> fixture)
    {
        _fixture = fixture;
    }

    private static StoreService CreateService(
        PosDbContext context,
        bool subscriptionsEnabled = false,
        TimeProvider? timeProvider = null,
        bool published = true)
    {
        var unitOfWork = new UnitOfWork(context);
        var billing = Options.Create(new BillingOptions { SubscriptionsEnabled = subscriptionsEnabled });
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        var trial = new TrialSubscriptionOnRegister(
            billing,
            new SubscriptionPlanRepository(context),
            new StoreSubscriptionRepository(context),
            tenant);
        var acceptance = new MerchantAgreementAcceptanceService(
            new MerchantAgreementAcceptanceRepository(context),
            new MerchantAgreementDocumentRepository(context),
            unitOfWork,
            Options.Create(new MerchantAgreementOptions { Published = published }),
            timeProvider);
        return new StoreService(
            new StoreRepository(context),
            new UserRepository(context),
            new StoreSettingsRepository(context),
            unitOfWork,
            new BcryptPasswordHasher(),
            new RefreshTokenRepository(context),
            new StoreActivityChecker(
                new StoreRepository(context),
                new Microsoft.Extensions.Caching.Memory.MemoryCache(
                    new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions())),
            trial,
            acceptance,
            tenant,
            TestDataTransferConsent.Disabled,
            new RecordingDataTransferConsentRepository(),
            timeProvider);
    }

    [Fact]
    public async Task GetSummaryById_ReturnsNull_WhenStoreDoesNotExist()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var service = CreateService(context);
        var result = await service.GetSummaryByIdAsync(Guid.NewGuid());

        Assert.Null(result);
    }

    [Fact]
    public async Task RegisterStore_Success()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var service = CreateService(context);
        var dto = new CreateStoreDto
        {
            Name = "Test Store",
            Address = "123 Test St",
            Subdomain = "teststore",
            OwnerUsername = "teststore-owner",
            OwnerPassword = "Test123!",
            Email = "store@example.test",
            Cuit = "20-12345678-6",
            AcceptTerms = true,
            AcceptDpa = true,
        };

        var result = await service.RegisterAsync(dto);

        Assert.False(result.IsError);
        var store = await service.GetByIdAsync(result.Value.StoreId);
        Assert.NotNull(store);
        Assert.Equal("Test Store", store.Name);
        Assert.Equal("teststore", store.Subdomain);
        Assert.Equal("20123456786", store.Cuit);
        Assert.Equal("store@example.test", store.Email);
    }

    [Fact]
    public async Task RegisterStore_SelfSignupGateOff_WritesNothing()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();
        var stores = await context.Stores.IgnoreQueryFilters().CountAsync();
        var users = await context.Users.IgnoreQueryFilters().CountAsync();
        var acceptances = await context.MerchantAgreementAcceptances.IgnoreQueryFilters().CountAsync();
        var settings = await context.StoreSettings.IgnoreQueryFilters().CountAsync();

        var service = CreateService(context, published: false);
        var result = await service.RegisterAsync(new CreateStoreDto
        {
            Name = "Gate Store",
            Address = "123 Test St",
            Subdomain = "gatestore",
            OwnerUsername = "gatestore-owner",
            OwnerPassword = "Test123!",
            Email = "store@example.test",
            Cuit = "20-12345678-6",
            AcceptTerms = true,
            AcceptDpa = true,
        });

        Assert.True(result.IsError);
        Assert.Equal(MerchantAgreementErrorCodes.SelfSignupClosed, result.FirstError.Code);
        context.ChangeTracker.Clear();
        Assert.Equal(stores, await context.Stores.IgnoreQueryFilters().CountAsync());
        Assert.Equal(users, await context.Users.IgnoreQueryFilters().CountAsync());
        Assert.Equal(acceptances, await context.MerchantAgreementAcceptances.IgnoreQueryFilters().CountAsync());
        Assert.Equal(settings, await context.StoreSettings.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public async Task RegisterStore_SubscriptionsEnabled_CreatesTrialAndEventInSameSave()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var fixedNow = new DateTime(2026, 3, 1, 15, 0, 0, DateTimeKind.Utc);
        context.SubscriptionPlans.Add(SubscriptionPlan.Create(
            SubscriptionPlan.SeedIds.B0,
            "B0",
            "Band 0",
            19999.00m,
            0m,
            1_500_001m,
            isSelfServe: true,
            utcNow: fixedNow));
        await context.SaveChangesAsync();

        var clock = new FakeTimeProvider(new DateTimeOffset(fixedNow));
        var service = CreateService(context, subscriptionsEnabled: true, timeProvider: clock);
        var result = await service.RegisterAsync(new CreateStoreDto
        {
            Name = "Billing Store",
            Address = "1 Billing St",
            Subdomain = "billing-trial",
            OwnerUsername = "billing-trial-owner",
            OwnerPassword = "Test123!",
            Email = "store@example.test",
            Cuit = "20-12345678-6",
            AcceptTerms = true,
            AcceptDpa = true,
        });

        Assert.False(result.IsError);

        var sub = await context.StoreSubscriptions.SingleAsync(s => s.StoreId == result.Value.StoreId);
        Assert.Equal(SubscriptionStatus.Trial, sub.Status);
        Assert.Null(sub.AccessMode);
        Assert.Equal(SubscriptionPlan.SeedIds.B0, sub.PlanId);
        Assert.Equal($"store:{result.Value.StoreId}", sub.ExternalReference);
        Assert.Equal(fixedNow, sub.TrialStartedAt);
        Assert.Equal(fixedNow.AddMonths(3), sub.TrialEndsAt);

        var evt = await context.StoreSubscriptionEvents.SingleAsync(e => e.StoreSubscriptionId == sub.Id);
        Assert.Equal(StoreSubscriptionEvent.Reasons.TrialStarted, evt.Reason);
        Assert.Equal(SubscriptionStatus.Trial, evt.ToStatus);
        Assert.Null(evt.FromStatus);
    }

    [Fact]
    public async Task RegisterStore_DuplicateSubdomain_ReturnsValidationError()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var service = CreateService(context);
        var dto = new CreateStoreDto
        {
            Name = "Test Store",
            Address = "123 Test St",
            Subdomain = "duplicate",
            OwnerUsername = "duplicate-owner",
            OwnerPassword = "Test123!",
            Email = "store@example.test",
            Cuit = "20-12345678-6",
            AcceptTerms = true,
            AcceptDpa = true,
        };

        var created = await service.RegisterAsync(dto);
        Assert.False(created.IsError);

        dto.OwnerUsername = "duplicate-owner-2";
        var result = await service.RegisterAsync(dto);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.Subdomain", result.FirstError.Code);
        Assert.Equal("A store with this subdomain already exists.", result.FirstError.Description);
    }

    [Fact]
    public async Task RegisterStore_WithOwnerCredentials_CreatesOwnerUserWithHashedPassword()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var service = CreateService(context);
        var dto = new CreateStoreDto
        {
            Name = "Tenant Store",
            Address = "456 Owner St",
            Subdomain = "tenant-owner",
            OwnerUsername = "admin",
            OwnerPassword = "Test123!",
            Email = "store@example.test",
            Cuit = "20-12345678-6",
            AcceptTerms = true,
            AcceptDpa = true,
        };

        var result = await service.RegisterAsync(dto);

        Assert.False(result.IsError);
        var owner = await context.Users.SingleAsync(u => u.Username == "admin");
        Assert.Equal(result.Value.StoreId, owner.StoreId);
        Assert.Equal(UserRole.Manager, owner.Role);
        Assert.True(BCrypt.Net.BCrypt.Verify("Test123!", owner.PasswordHash));
    }

    [Fact]
    public async Task RegisterStore_WithExistingOwnerUsername_ReturnsValidationError()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        context.Users.Add(new User
        {
            Id = Guid.NewGuid(),
            Username = "admin",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Existing123!"),
            FullName = "Existing Admin",
            Role = UserRole.Manager,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var dto = new CreateStoreDto
        {
            Name = "Tenant Store",
            Address = "456 Owner St",
            Subdomain = "tenant-owner-existing",
            OwnerUsername = "admin",
            OwnerPassword = "Test123!",
            Email = "store@example.test",
            Cuit = "20-12345678-6",
            AcceptTerms = true,
            AcceptDpa = true,
        };

        var result = await service.RegisterAsync(dto);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.OwnerUsername", result.FirstError.Code);
        Assert.Equal("A user with this username already exists.", result.FirstError.Description);
    }


    [Fact]
    public async Task Update_WithFooterMessage_PersistsFooterMessage()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var service = CreateService(context);
        var created = await service.RegisterAsync(new CreateStoreDto
        {
            Name = "Footer Store",
            Address = "123 Footer St",
            Subdomain = "footer-store",
            OwnerUsername = "footer-store-owner",
            OwnerPassword = "Test123!",
            Email = "store@example.test",
            Cuit = "20-12345678-6",
            AcceptTerms = true,
            AcceptDpa = true,
        });
        Assert.False(created.IsError);

        var updated = await service.UpdateAsync(created.Value.StoreId, new UpdateStoreDto
        {
            FooterMessage = "Gracias por su compra"
        });

        Assert.False(updated.IsError);
        Assert.Equal("Gracias por su compra", updated.Value.FooterMessage);

        using var verifyContext = _fixture.CreateContext();
        var persisted = await verifyContext.Stores.SingleAsync(s => s.Id == created.Value.StoreId);
        Assert.Equal("Gracias por su compra", persisted.FooterMessage);
    }

    [Fact]
    public async Task Update_WithoutFooterMessage_KeepsExistingFooterMessage()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var service = CreateService(context);
        var created = await service.RegisterAsync(new CreateStoreDto
        {
            Name = "Footer Keep Store",
            Address = "123 Footer St",
            Subdomain = "footer-keep-store",
            OwnerUsername = "footer-keep-store-owner",
            OwnerPassword = "Test123!",
            Email = "store@example.test",
            Cuit = "20-12345678-6",
            AcceptTerms = true,
            AcceptDpa = true,
        });
        Assert.False(created.IsError);

        await service.UpdateAsync(created.Value.StoreId, new UpdateStoreDto { FooterMessage = "Gracias por su compra" });
        var renamed = await service.UpdateAsync(created.Value.StoreId, new UpdateStoreDto { Name = "Renamed Store" });

        Assert.False(renamed.IsError);
        Assert.Equal("Renamed Store", renamed.Value.Name);
        Assert.Equal("Gracias por su compra", renamed.Value.FooterMessage);
    }

    [Fact]
    public async Task Update_WithFooterMessageOver500Chars_ReturnsValidationError()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var service = CreateService(context);
        var created = await service.RegisterAsync(new CreateStoreDto
        {
            Name = "Footer Limit Store",
            Address = "123 Footer St",
            Subdomain = "footer-limit-store",
            OwnerUsername = "footer-limit-store-owner",
            OwnerPassword = "Test123!",
            Email = "store@example.test",
            Cuit = "20-12345678-6",
            AcceptTerms = true,
            AcceptDpa = true,
        });
        Assert.False(created.IsError);

        var result = await service.UpdateAsync(created.Value.StoreId, new UpdateStoreDto { FooterMessage = new string('x', 501) });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.FooterMessage", result.FirstError.Code);
        Assert.Equal("Store footer message must be at most 500 characters long.", result.FirstError.Description);
    }

    [Fact]
    public async Task Update_FiscalData_PersistsValidCuit_AndRejectsBadCheckDigit()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var service = CreateService(context);
        var created = await service.RegisterAsync(new CreateStoreDto
        {
            Name = "Fiscal Store",
            Address = "Av. Corrientes 1234",
            Subdomain = "fiscal-store",
            OwnerUsername = "fiscal-store-owner",
            OwnerPassword = "Test123!",
            Email = "store@example.test",
            Cuit = "20-12345678-6",
            AcceptTerms = true,
            AcceptDpa = true,
        });
        Assert.False(created.IsError);

        var bad = await service.UpdateAsync(created.Value.StoreId, new UpdateStoreDto { Cuit = "20123456787" });
        Assert.True(bad.IsError);
        Assert.Equal("Store.Cuit", bad.FirstError.Code);

        var ok = await service.UpdateAsync(created.Value.StoreId, new UpdateStoreDto
        {
            Cuit = "20-12345678-6",
            LegalName = "Fiscal SRL",
            IvaCondition = "ResponsableInscripto",
            GrossIncomeNumber = "901-123456-7",
            ActivityStartDate = new DateOnly(2020, 3, 1)
        });
        Assert.False(ok.IsError);
        Assert.Equal("20123456786", ok.Value.Cuit);
        Assert.Equal("ResponsableInscripto", ok.Value.IvaCondition);
        Assert.Equal(new DateOnly(2020, 3, 1), ok.Value.ActivityStartDate);

        var unknownIva = await service.UpdateAsync(created.Value.StoreId, new UpdateStoreDto { IvaCondition = "Inventado" });
        Assert.True(unknownIva.IsError);
        Assert.Equal("Store.IvaCondition", unknownIva.FirstError.Code);
    }
}
