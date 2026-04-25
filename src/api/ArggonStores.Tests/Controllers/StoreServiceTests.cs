using ArggonStores.Application.DTOs;
using ArggonStores.Application.Services;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class StoreServiceTests
{
    private readonly IServiceProvider _services;

    public StoreServiceTests()
    {
        var services = new ServiceCollection();
        services.AddDbContext<PosDbContext>(options =>
            options.UseInMemoryDatabase("TestDb"));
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

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateAsync(dto));
    }
}