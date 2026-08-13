using ArggonStores.Application.Auth;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Auth;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class StoreServiceTests
{
    private readonly IServiceProvider _services;

    public StoreServiceTests()
    {
        var services = new ServiceCollection();
        var databaseName = $"StoreServiceTests_{Guid.NewGuid()}";
        services.AddDbContext<PosDbContext>(options =>
            options.UseInMemoryDatabase(databaseName));
        services.AddScoped<IStoreRepository, StoreRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<ISaleRepository, SaleRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IStoreInventoryRepository, StoreInventoryRepository>();
        services.AddScoped<IStockMovementRepository, StockMovementRepository>();
        services.AddScoped<ICartRepository, CartRepository>();
        services.AddScoped<IStoreProductRepository, StoreProductRepository>();
        services.AddScoped<IStoreProductPriceRepository, StoreProductPriceRepository>();
        services.AddScoped<IStorefrontProductRepository, StorefrontProductRepository>();
        services.AddScoped<IPaymentTransactionRepository, PaymentTransactionRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IStoreProductPriceResolver, StoreProductPriceResolver>();
        services.AddScoped<IPasswordHasher, BcryptPasswordHasher>();
        services.AddScoped<StoreService>();
        services.AddScoped<StoreProductService>();
        _services = services.BuildServiceProvider();
    }

    [Fact]
    public async Task GetAll_ReturnsEmptyList_WhenNoStores()
    {
        using var scope = _services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();

        var service = scope.ServiceProvider.GetRequiredService<StoreService>();
        var result = await service.GetAllAsync();

        Assert.Empty(result);
    }

    [Fact]
    public async Task CreateStore_Success()
    {
        using var scope = _services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();

        var service = scope.ServiceProvider.GetRequiredService<StoreService>();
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
        using var scope = _services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();

        var service = scope.ServiceProvider.GetRequiredService<StoreService>();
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
        using var scope = _services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();

        var service = scope.ServiceProvider.GetRequiredService<StoreService>();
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
        using var scope = _services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();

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

        var service = scope.ServiceProvider.GetRequiredService<StoreService>();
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
