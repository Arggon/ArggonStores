using ArggonStores.Application.Auth;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Auth;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using ErrorOr;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Controllers;

public class StoreServiceTests : IClassFixture<PostgreSqlDatabaseFixture<StoreServiceTests>>
{
    private readonly PostgreSqlDatabaseFixture<StoreServiceTests> _fixture;

    public StoreServiceTests(PostgreSqlDatabaseFixture<StoreServiceTests> fixture)
    {
        _fixture = fixture;
    }

    private static StoreService CreateService(PosDbContext context)
        => new(new StoreRepository(context), new UserRepository(context), new StoreSettingsRepository(context), new UnitOfWork(context), new BcryptPasswordHasher(),
            new RefreshTokenRepository(context), new StoreActivityChecker(new StoreRepository(context), new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions())));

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
    public async Task CreateStore_Success()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var service = CreateService(context);
        var dto = new CreateStoreDto
        {
            Name = "Test Store",
            Address = "123 Test St",
            Subdomain = "teststore"
        };

        var result = await service.CreateAsync(dto);

        Assert.False(result.IsError);
        Assert.Equal("Test Store", result.Value.Name);
        Assert.Equal("teststore", result.Value.Subdomain);
    }

    [Fact]
    public async Task CreateStore_DuplicateSubdomain_ReturnsValidationError()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var service = CreateService(context);
        var dto = new CreateStoreDto
        {
            Name = "Test Store",
            Address = "123 Test St",
            Subdomain = "duplicate"
        };

        var created = await service.CreateAsync(dto);
        Assert.False(created.IsError);

        var result = await service.CreateAsync(dto);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.Subdomain", result.FirstError.Code);
        Assert.Equal("A store with this subdomain already exists.", result.FirstError.Description);
    }

    [Fact]
    public async Task CreateStore_WithOwnerCredentials_CreatesOwnerUserWithHashedPassword()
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
            OwnerPassword = "Test123!"
        };

        var result = await service.CreateAsync(dto);

        Assert.False(result.IsError);
        var owner = await context.Users.SingleAsync(u => u.Username == "admin");
        Assert.Equal(result.Value.Id, owner.StoreId);
        Assert.Equal(UserRole.Manager, owner.Role);
        Assert.True(BCrypt.Net.BCrypt.Verify("Test123!", owner.PasswordHash));
    }

    [Fact]
    public async Task CreateStore_WithExistingOwnerUsername_ReturnsValidationError()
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
            OwnerPassword = "Test123!"
        };

        var result = await service.CreateAsync(dto);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Store.OwnerUsername", result.FirstError.Code);
        Assert.Equal("A user with this username already exists.", result.FirstError.Description);
    }

    // ── UpdateAsync: FooterMessage ───────────────────────────────────

    [Fact]
    public async Task Update_WithFooterMessage_PersistsFooterMessage()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var service = CreateService(context);
        var created = await service.CreateAsync(new CreateStoreDto
        {
            Name = "Footer Store",
            Address = "123 Footer St",
            Subdomain = "footer-store"
        });
        Assert.False(created.IsError);

        var updated = await service.UpdateAsync(created.Value.Id, new UpdateStoreDto
        {
            FooterMessage = "Gracias por su compra"
        });

        Assert.False(updated.IsError);
        Assert.Equal("Gracias por su compra", updated.Value.FooterMessage);

        using var verifyContext = _fixture.CreateContext();
        var persisted = await verifyContext.Stores.SingleAsync(s => s.Id == created.Value.Id);
        Assert.Equal("Gracias por su compra", persisted.FooterMessage);
    }

    [Fact]
    public async Task Update_WithoutFooterMessage_KeepsExistingFooterMessage()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var service = CreateService(context);
        var created = await service.CreateAsync(new CreateStoreDto
        {
            Name = "Footer Keep Store",
            Address = "123 Footer St",
            Subdomain = "footer-keep-store"
        });
        Assert.False(created.IsError);

        await service.UpdateAsync(created.Value.Id, new UpdateStoreDto { FooterMessage = "Gracias por su compra" });
        var renamed = await service.UpdateAsync(created.Value.Id, new UpdateStoreDto { Name = "Renamed Store" });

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
        var created = await service.CreateAsync(new CreateStoreDto
        {
            Name = "Footer Limit Store",
            Address = "123 Footer St",
            Subdomain = "footer-limit-store"
        });
        Assert.False(created.IsError);

        var result = await service.UpdateAsync(created.Value.Id, new UpdateStoreDto { FooterMessage = new string('x', 501) });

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
        var created = await service.CreateAsync(new CreateStoreDto
        {
            Name = "Fiscal Store",
            Address = "Av. Corrientes 1234",
            Subdomain = "fiscal-store"
        });
        Assert.False(created.IsError);

        var bad = await service.UpdateAsync(created.Value.Id, new UpdateStoreDto { Cuit = "20123456787" });
        Assert.True(bad.IsError);
        Assert.Equal("Store.Cuit", bad.FirstError.Code);

        var ok = await service.UpdateAsync(created.Value.Id, new UpdateStoreDto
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

        var unknownIva = await service.UpdateAsync(created.Value.Id, new UpdateStoreDto { IvaCondition = "Inventado" });
        Assert.True(unknownIva.IsError);
        Assert.Equal("Store.IvaCondition", unknownIva.FirstError.Code);
    }
}
