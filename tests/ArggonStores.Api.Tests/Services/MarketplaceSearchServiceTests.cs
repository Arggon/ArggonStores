using ArggonStores.Application.Marketplace;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Shared.Store;
using Moq;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Services;

public class MarketplaceSearchServiceTests
{
    private static readonly Guid ProductId = Guid.NewGuid();

    [Fact]
    public async Task SearchProductsAsync_ReturnsPaginatedResponseAtProductLevel()
    {
        var repo = new Mock<IMarketplaceSearchRepository>();
        repo.Setup(r => r.SearchAsync("milk", 2, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MarketplacePaginatedResult
            {
                Items = new List<MarketplaceSearchQueryItem>
                {
                    new()
                    {
                        ProductId = ProductId,
                        ProductName = "Fresh Milk 1L",
                        Barcode = "123",
                        UnitType = "Unit",
                        Stores = new List<MarketplaceStoreQueryItem>
                        {
                            new() { ProductId = ProductId, StoreId = Guid.NewGuid(), StoreName = "Store A", Subdomain = "a", Stock = 5m, Price = 1.5m }
                        }
                    }
                },
                TotalCount = 25
            });

        var service = CreateService(repo.Object);
        var result = await service.SearchProductsAsync("milk", null, null, 2, 5);

        Assert.Equal(2, result.Page);
        Assert.Equal(5, result.PageSize);
        Assert.Equal(25, result.TotalCount);

        var item = Assert.Single(result.Items);
        Assert.Equal("Fresh Milk 1L", item.ProductName);
        Assert.Equal(1.5m, item.Price);
        var store = Assert.Single(item.Stores);
        Assert.Equal("Store A", store.StoreName);
        Assert.Null(store.Distance);
    }

    [Fact]
    public async Task SearchProductsAsync_NullQuery_ReturnsEmptyPage()
    {
        var service = CreateService(new Mock<IMarketplaceSearchRepository>().Object);
        var result = await service.SearchProductsAsync(null, null, null);

        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalCount);
        Assert.Equal(1, result.Page);
    }

    [Fact]
    public async Task SearchProductsAsync_WithCoordinates_ComputesDistanceAndSorts()
    {
        var repo = new Mock<IMarketplaceSearchRepository>();
        repo.Setup(r => r.SearchAsync("milk", 1, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MarketplacePaginatedResult
            {
                Items = new List<MarketplaceSearchQueryItem>
                {
                    new()
                    {
                        ProductId = ProductId,
                        ProductName = "Milk",
                        UnitType = "Unit",
                        Stores = new List<MarketplaceStoreQueryItem>
                        {
                            new() { ProductId = ProductId, StoreId = Guid.NewGuid(), StoreName = "Far", Subdomain = "far", Stock = 2m, Price = 2m, Latitude = 10.001, Longitude = 10.001 },
                            new() { ProductId = ProductId, StoreId = Guid.NewGuid(), StoreName = "Near", Subdomain = "near", Stock = 3m, Price = 1.5m, Latitude = 10.0, Longitude = 10.0 }
                        }
                    }
                },
                TotalCount = 1
            });

        var service = CreateService(repo.Object);
        var result = await service.SearchProductsAsync("milk", 10.0, 10.0, 1, 20);

        var item = Assert.Single(result.Items);
        Assert.Equal("Near", item.Stores[0].StoreName); // nearest first
        Assert.NotNull(item.Stores[0].Distance);
        Assert.Equal(1.5m, item.Price); // minimum price across stores
    }

    private static MarketplaceSearchService CreateService(IMarketplaceSearchRepository repo)
    {
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        return new MarketplaceSearchService(repo, tenant);
    }

    [Fact]
    public async Task GetProductStoresAsync_ReturnsStoresFromRepository()
    {
        var repo = new Mock<IMarketplaceSearchRepository>();
        repo.Setup(r => r.GetProductStoresAsync(ProductId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new MarketplaceStoreQueryItem { StoreId = Guid.NewGuid(), StoreName = "Store A", Subdomain = "a", Stock = 5m, Price = 3.5m },
                new MarketplaceStoreQueryItem { StoreId = Guid.NewGuid(), StoreName = "Store B", Subdomain = "b", Stock = 2m, Price = 4m }
            ]);

        var service = CreateService(repo.Object);
        var result = await service.GetProductStoresAsync(ProductId);

        Assert.Equal(2, result.Count);
        Assert.Equal("Store A", result[0].StoreName);
        Assert.Equal(3.5m, result[0].Price);
        Assert.Equal(5m, result[0].Stock);
    }

    [Fact]
    public async Task GetProductStoresAsync_ElevatesToPlatformForQueryAndRestoresStaffTenant()
    {
        var staffStore = Guid.NewGuid();
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        using (tenant.RunAs(staffStore, "staff-jwt"))
        {
            var sawPlatform = false;
            var repo = new Mock<IMarketplaceSearchRepository>();
            repo.Setup(r => r.GetProductStoresAsync(ProductId, It.IsAny<CancellationToken>()))
                .Callback(() =>
                {
                    Assert.True(tenant.IsPlatform);
                    Assert.False(tenant.HasStore);
                    sawPlatform = true;
                })
                .ReturnsAsync([
                    new MarketplaceStoreQueryItem
                    {
                        StoreId = Guid.NewGuid(),
                        StoreName = "Other",
                        Subdomain = "other",
                        Stock = 1m,
                        Price = 9m
                    }
                ]);

            var service = new MarketplaceSearchService(repo.Object, tenant);
            var result = await service.GetProductStoresAsync(ProductId);

            Assert.True(sawPlatform);
            Assert.Single(result);
            Assert.True(tenant.HasStore);
            Assert.Equal(staffStore, tenant.StoreId);
            Assert.False(tenant.IsPlatform);
        }
    }
}
