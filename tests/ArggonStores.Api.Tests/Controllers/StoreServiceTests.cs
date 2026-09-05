using ArggonStores.Application.Auth;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Auth;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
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
        => new(new StoreRepository(context), new UserRepository(context), new StoreSettingsRepository(context), new UnitOfWork(context), new BcryptPasswordHasher());

    [Fact]
    public async Task GetAll_ReturnsEmptyList_WhenNoStores()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var service = CreateService(context);
        var result = await service.GetAllAsync();

        Assert.Empty(result);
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

        Assert.NotNull(result);
        Assert.Equal("Test Store", result.Name);
        Assert.Equal("teststore", result.Subdomain);
    }

    [Fact]
    public async Task CreateStore_ThrowsException_WhenDuplicateSubdomain()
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

        await service.CreateAsync(dto);

        await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateAsync(dto));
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

        var owner = await context.Users.SingleAsync(u => u.Username == "admin");
        Assert.Equal(result.Id, owner.StoreId);
        Assert.Equal(UserRole.Manager, owner.Role);
        Assert.True(BCrypt.Net.BCrypt.Verify("Test123!", owner.PasswordHash));
    }

    [Fact]
    public async Task CreateStore_WithExistingOwnerUsername_ThrowsException()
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

        await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateAsync(dto));
    }
}
