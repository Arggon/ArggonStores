using System.IdentityModel.Tokens.Jwt;
using ArggonStores.Shared.Products;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Shared;
using ArggonStores.Application.Products;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Inventory;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

public class MultiTenantIsolationTests : IClassFixture<PostgreSqlDatabaseFixture<MultiTenantIsolationTests>>, IAsyncLifetime
{
    private static readonly Guid StoreAId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid StoreBId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid StoreAUserId = Guid.Parse("11111111-aaaa-aaaa-aaaa-111111111111");
    private static readonly Guid StoreBUserId = Guid.Parse("22222222-bbbb-bbbb-bbbb-222222222222");
    private static readonly Guid UserWithoutStoreId = Guid.Parse("33333333-cccc-cccc-cccc-333333333333");
    private static readonly Guid ProductAId = Guid.Parse("44444444-aaaa-aaaa-aaaa-444444444444");
    private static readonly Guid ProductBId = Guid.Parse("55555555-bbbb-bbbb-bbbb-555555555555");
    private static readonly Guid TestCategoryId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid CategoryBId = Guid.Parse("66666666-bbbb-bbbb-bbbb-666666666666");

    private readonly PostgreSqlDatabaseFixture<MultiTenantIsolationTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public MultiTenantIsolationTests(PostgreSqlDatabaseFixture<MultiTenantIsolationTests> fixture)
    {
        _fixture = fixture;
        // Fail-closed production TenantContext (Security #1038 P2 / Architect round 4).
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await SeedTestDataAsync(context);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    [Fact]
    public async Task GetProducts_StoreAUser_SeesOnlyStoreAProducts()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<ProductDto>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(ProductAId, result.Items[0].Id);
        Assert.Equal("Product A1", result.Items[0].Name);
        Assert.DoesNotContain(result.Items, item => item.Id == ProductBId || item.Name == "Product B1");
    }

    [Fact]
    public async Task GetProducts_StoreBUser_SeesOnlyStoreBProducts()
    {
        SetAuthorization(StoreBUserId);

        var response = await _client.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<ProductDto>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(ProductBId, result.Items[0].Id);
        Assert.Equal("Product B1", result.Items[0].Name);
        Assert.DoesNotContain(result.Items, item => item.Id == ProductAId || item.Name == "Product A1");
    }

    [Fact]
    public async Task GetProducts_UserWithoutStore_ReturnsForbid()
    {
        SetAuthorization(UserWithoutStoreId);

        var response = await _client.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetCatalog_StoreAUser_ReturnsAllActiveProducts()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync("/api/products/catalog");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<ProductCatalogDto>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(2, result!.Items.Count);
        Assert.Contains(result.Items, p => p.Id == ProductAId);
        Assert.Contains(result.Items, p => p.Id == ProductBId);
    }

    [Fact]
    public async Task GetCatalog_StoreBUser_ReturnsAllActiveProducts()
    {
        SetAuthorization(StoreBUserId);

        var response = await _client.GetAsync("/api/products/catalog");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<ProductCatalogDto>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(2, result!.Items.Count);
        Assert.Contains(result.Items, p => p.Id == ProductAId);
        Assert.Contains(result.Items, p => p.Id == ProductBId);
    }

    [Fact]
    public async Task GetCatalog_UserWithoutStore_ReturnsForbid()
    {
        SetAuthorization(UserWithoutStoreId);

        var response = await _client.GetAsync("/api/products/catalog");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetByBarcode_ForeignStoreProduct_Returns200()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync("/api/products/barcode/9000000000002");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var product = await response.Content.ReadFromJsonAsync<ProductDto>(JsonOptions);
        Assert.NotNull(product);
        Assert.Equal(ProductBId, product!.Id);
        Assert.Equal("Product B1", product.Name);
        Assert.Equal(0m, product.Price);
    }

    [Fact]
    public async Task GetByBarcode_OwnStoreProduct_Returns200()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync("/api/products/barcode/9000000000001");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var product = await response.Content.ReadFromJsonAsync<ProductDto>(JsonOptions);
        Assert.NotNull(product);
        Assert.Equal(ProductAId, product!.Id);
        Assert.Equal("Product A1", product.Name);
        Assert.Equal(10.00m, product.Price);
    }

    [Fact]
    public async Task GetStorefrontProduct_WithoutSubdomain_Returns400()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{ProductAId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetStorefrontProduct_ForeignStoreSubdomain_Returns404()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{ProductBId}?subdomain=store-a");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetStorefrontProduct_OwnStoreSubdomain_Returns200()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{ProductAId}?subdomain=store-a");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var product = await response.Content.ReadFromJsonAsync<StorefrontProductDto>(JsonOptions);
        Assert.NotNull(product);
        Assert.Equal(ProductAId, product!.Id);
        Assert.Equal("Product A1", product.Name);
    }

    [Fact]
    public async Task GetSales_StoreAUser_SeesOnlyStoreASales()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync("/api/sales");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<SaleResponse>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal("SALE-A-001", result.Items[0].ReceiptNumber);
        Assert.Equal(11.00m, result.Items[0].Total);
        Assert.DoesNotContain(result.Items, item => item.ReceiptNumber == "SALE-B-001");
    }

    [Fact]
    public async Task GetStats_StoreAUser_SeesOnlyStoreAStats()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync("/api/sales/stats");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<SalesStatsResponse>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(11.00m, result.TotalRevenue);
        Assert.Equal(1, result.TransactionCount);
        Assert.Equal(11.00m, result.AverageSale);
        Assert.Equal(0, result.LowStockCount);
    }

    [Fact]
    public async Task GetStats_UserWithoutStore_ReturnsForbid()
    {
        SetAuthorization(UserWithoutStoreId);

        var response = await _client.GetAsync("/api/sales/stats");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetOrders_StoreAUser_SeesOnlyStoreAOrders()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync("/api/storefront/orders");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<EcommerceOrderDto>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal("Alice Store A", result.Items[0].CustomerName);
        Assert.Equal("Paid", result.Items[0].Status);
        Assert.Single(result.Items[0].Items);
        Assert.Equal(ProductAId, result.Items[0].Items[0].ProductId);
        Assert.DoesNotContain(result.Items, item => item.CustomerName == "Bob Store B");
    }

    [Fact]
    public async Task GetStoreProducts_StoreAUser_StoreB_ReturnsForbid()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync($"/api/stores/{StoreBId}/products");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetStoreInventory_StoreAUser_StoreB_ReturnsForbid()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync($"/api/stores/{StoreBId}/inventory");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UpdateInventory_StoreAUser_StoreB_ReturnsForbid()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.PutAsJsonAsync(
            $"/api/stores/{StoreBId}/inventory/{ProductBId}",
            new UpdateInventoryDto { Stock = 5, MinStock = 1 });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UpdateStoreProductPrice_StoreAUser_StoreB_ReturnsForbid()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.PutAsJsonAsync(
            $"/api/stores/{StoreBId}/products/{ProductBId}/price",
            new UpdateStoreProductPriceRequest { Price = 12.00m });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task SelectProducts_StoreAUser_StoreB_ReturnsForbid()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.PostAsJsonAsync(
            $"/api/stores/{StoreBId}/products",
            new SelectProductsRequest { ProductIds = [ProductBId] });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetStoreById_StoreAUser_StoreB_ReturnsForbid()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync($"/api/stores/{StoreBId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UpdateStore_StoreAUser_StoreB_ReturnsForbid()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.PutAsJsonAsync(
            $"/api/stores/{StoreBId}",
            new UpdateStoreDto { Name = "Renamed" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DeleteStore_StoreAUser_StoreB_ReturnsForbid()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.DeleteAsync($"/api/stores/{StoreBId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetStoreProducts_StoreAUser_OwnStore_ReturnsOk()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync($"/api/stores/{StoreAId}/products");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<List<ProductDto>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Single(result!);
        Assert.Equal(ProductAId, result![0].Id);
    }

    [Fact]
    public async Task GetStoreInventory_StoreAUser_OwnStore_ReturnsOk()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync($"/api/stores/{StoreAId}/inventory");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<List<InventoryDto>>(JsonOptions);
        Assert.NotNull(result);
    }

    [Fact]
    public async Task GetStoreById_StoreAUser_OwnStore_ReturnsOk()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync($"/api/stores/{StoreAId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<StoreDto>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal(StoreAId, result!.Id);
    }

    [Fact]
    public async Task UpdateStore_StoreAUser_OwnStore_ReturnsOk()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.PutAsJsonAsync(
            $"/api/stores/{StoreAId}",
            new UpdateStoreDto { Name = "Store A Updated" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<StoreDto>(JsonOptions);
        Assert.NotNull(result);
        Assert.Equal("Store A Updated", result!.Name);
    }

    [Fact]
    public async Task DeleteStore_StoreAUser_OwnStore_ReturnsNoContent()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.DeleteAsync($"/api/stores/{StoreAId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task UpdateProduct_StoreAManager_ForeignStoreProduct_Returns403AndUnchanged()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.PutAsJsonAsync(
            $"/api/products/{ProductBId}",
            new UpdateProductRequest
            {
                Barcode = "9000000000002",
                Name = "Hijacked",
                Price = 99.00m,
                UnitType = "Unit",
                TaxRate = 0.10m,
                CategoryId = TestCategoryId
            });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var product = await context.Products.SingleAsync(p => p.Id == ProductBId);
        Assert.Equal("Product B1", product.Name);
    }

    [Fact]
    public async Task UpdateProduct_StoreAManager_OwnProduct_Returns200()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.PutAsJsonAsync(
            $"/api/products/{ProductAId}",
            new UpdateProductRequest
            {
                Barcode = "9000000000001",
                Name = "Product A1 Updated",
                Price = 12.00m,
                UnitType = "Unit",
                TaxRate = 0.10m,
                CategoryId = TestCategoryId
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var product = await response.Content.ReadFromJsonAsync<ProductDetailDto>(JsonOptions);
        Assert.NotNull(product);
        Assert.Equal("Product A1 Updated", product!.Name);
        Assert.Equal(12.00m, product.Price);
    }

    [Fact]
    public async Task DeleteProduct_StoreAManager_ForeignStoreProduct_Returns403AndStillActive()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.DeleteAsync($"/api/products/{ProductBId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var product = await context.Products.SingleAsync(p => p.Id == ProductBId);
        Assert.True(product.IsActive);

        SetAuthorization(StoreBUserId);
        var storeBResponse = await _client.GetAsync($"/api/products/{ProductBId}");
        Assert.Equal(HttpStatusCode.OK, storeBResponse.StatusCode);
    }

    // Issue #729: being linked to a product (shared catalog) must not grant the
    // right to edit or delete the owning store's catalog row.
    [Fact]
    public async Task UpdateProduct_StoreAManager_LinkedButForeignOwnedProduct_Returns403AndUnchanged()
    {
        await LinkProductToStoreAsync(StoreAId, ProductBId);
        SetAuthorization(StoreAUserId);

        var response = await _client.PutAsJsonAsync(
            $"/api/products/{ProductBId}",
            new UpdateProductRequest
            {
                Barcode = "9000000000002",
                Name = "Hijacked",
                Price = 1.00m,
                UnitType = "Unit",
                TaxRate = 0.10m,
                CategoryId = TestCategoryId
            });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var product = await context.Products.AsNoTracking().SingleAsync(p => p.Id == ProductBId);
        Assert.Equal("Product B1", product.Name);
    }

    [Fact]
    public async Task DeleteProduct_StoreAManager_LinkedButForeignOwnedProduct_Returns403AndStillActive()
    {
        await LinkProductToStoreAsync(StoreAId, ProductBId);
        SetAuthorization(StoreAUserId);

        var response = await _client.DeleteAsync($"/api/products/{ProductBId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var product = await context.Products.AsNoTracking().SingleAsync(p => p.Id == ProductBId);
        Assert.True(product.IsActive);
    }

    [Fact]
    public async Task CreateProduct_StoreAManager_IsOwnedByStoreA()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.PostAsJsonAsync("/api/products", new CreateProductRequest
        {
            Barcode = "9000000000729",
            Name = "Owned Product",
            Price = 5.00m,
            UnitType = "Unit",
            TaxRate = 0.10m,
            CategoryId = TestCategoryId
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<ProductDetailDto>(JsonOptions);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var product = await context.Products.AsNoTracking().SingleAsync(p => p.Id == created!.Id);
        Assert.Equal(StoreAId, product.OwnerStoreId);
    }

    [Fact]
    public async Task UpdateCategory_StoreAManager_ForeignStoreCategory_Returns403AndUnchanged()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.PutAsJsonAsync(
            $"/api/categories/{CategoryBId}",
            new UpdateCategoryRequest { Name = "Hijacked" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var category = await context.Categories.AsNoTracking().SingleAsync(c => c.Id == CategoryBId);
        Assert.Equal("Store B Category", category.Name);
    }

    [Fact]
    public async Task DeleteCategory_StoreAManager_ForeignStoreCategory_Returns403AndStillExists()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.DeleteAsync($"/api/categories/{CategoryBId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        Assert.True(await context.Categories.AnyAsync(c => c.Id == CategoryBId));
    }

    [Fact]
    public async Task UpdateCategory_StoreBManager_OwnCategory_Returns200()
    {
        SetAuthorization(StoreBUserId);

        var response = await _client.PutAsJsonAsync(
            $"/api/categories/{CategoryBId}",
            new UpdateCategoryRequest { Name = "Store B Renamed" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Issue #729: a Platform-owned (shared) product is read-only for every store,
    // but each linked store keeps managing its own price and stock for it.
    private async Task<Guid> SeedPlatformProductLinkedToBothStoresAsync()
    {
        var productId = Guid.NewGuid();
        await using var context = _fixture.CreateContext();
        var product = new Product(productId, "9000000000800", "Platform Product", null, UnitType.Unit, 0.10m, TestCategoryId, DateTime.UtcNow);
        Assert.Equal(OwnerType.Platform, product.OwnerType);
        context.Products.Add(product);
        await context.SaveChangesAsync();
        await LinkProductToStoreAsync(StoreAId, productId);
        await LinkProductToStoreAsync(StoreBId, productId);
        await using var inventoryContext = _fixture.CreateContext();
        inventoryContext.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), StoreAId, productId, 10m, 1, DateTime.UtcNow));
        await inventoryContext.SaveChangesAsync();
        return productId;
    }

    [Fact]
    public async Task UpdateProduct_StoreAManager_PlatformProduct_Returns403AndUnchanged()
    {
        var productId = await SeedPlatformProductLinkedToBothStoresAsync();
        SetAuthorization(StoreAUserId);

        var response = await _client.PutAsJsonAsync($"/api/products/{productId}", new UpdateProductRequest
        {
            Barcode = "9000000000800",
            Name = "Hijacked",
            Price = 1.00m,
            UnitType = "Unit",
            TaxRate = 0.10m,
            CategoryId = TestCategoryId
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await using var context = _fixture.CreateContext();
        var product = await context.Products.AsNoTracking().SingleAsync(p => p.Id == productId);
        Assert.Equal("Platform Product", product.Name);
    }

    [Fact]
    public async Task DeleteProduct_StoreAManager_PlatformProduct_Returns403AndStillActive()
    {
        var productId = await SeedPlatformProductLinkedToBothStoresAsync();
        SetAuthorization(StoreAUserId);

        var response = await _client.DeleteAsync($"/api/products/{productId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await using var context = _fixture.CreateContext();
        Assert.True((await context.Products.AsNoTracking().SingleAsync(p => p.Id == productId)).IsActive);
    }

    [Fact]
    public async Task PlatformProduct_LinkedStore_CanStillEditItsPriceAndStock()
    {
        var productId = await SeedPlatformProductLinkedToBothStoresAsync();
        SetAuthorization(StoreAUserId);

        var price = await _client.PutAsJsonAsync(
            $"/api/stores/{StoreAId}/products/{productId}/price",
            new UpdateStoreProductPriceRequest { Price = 42.00m });
        var stock = await _client.PutAsJsonAsync(
            $"/api/stores/{StoreAId}/inventory/{productId}",
            new UpdateInventoryDto { Stock = 7, MinStock = 2 });

        Assert.Equal(HttpStatusCode.OK, price.StatusCode);
        Assert.Equal(HttpStatusCode.OK, stock.StatusCode);
    }

    [Fact]
    public async Task UpdateAndDeleteProduct_MissingId_Returns404()
    {
        SetAuthorization(StoreAUserId);
        var missing = Guid.NewGuid();

        var update = await _client.PutAsJsonAsync($"/api/products/{missing}", new UpdateProductRequest
        {
            Barcode = "9000000000801",
            Name = "Ghost",
            Price = 1.00m,
            UnitType = "Unit",
            TaxRate = 0.10m,
            CategoryId = TestCategoryId
        });
        var delete = await _client.DeleteAsync($"/api/products/{missing}");

        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
    }

    [Fact]
    public async Task UpdateAndDeleteCategory_MissingId_Returns404()
    {
        SetAuthorization(StoreAUserId);
        var missing = Guid.NewGuid();

        var update = await _client.PutAsJsonAsync($"/api/categories/{missing}", new UpdateCategoryRequest { Name = "Ghost" });
        var delete = await _client.DeleteAsync($"/api/categories/{missing}");

        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
    }

    private async Task LinkProductToStoreAsync(Guid storeId, Guid productId)
    {
        await using var context = _fixture.CreateContext();
        context.StoreProducts.Add(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            ProductId = productId,
            AddedAt = DateTime.UtcNow,
            IsActive = true
        });
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task DeleteProduct_StoreAManager_OwnProduct_ReturnsNoContent()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.DeleteAsync($"/api/products/{ProductAId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task StorefrontProducts_StoreASubdomain_ReturnsOnlyStoreAProducts()
    {
        var response = await _client.GetAsync("/api/storefront/products?subdomain=store-a");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<StorefrontProductDto>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(ProductAId, result.Items[0].Id);
        Assert.Equal("Product A1", result.Items[0].Name);
        Assert.Equal(50m, result.Items[0].AvailableStock);
        Assert.DoesNotContain(result.Items, item => item.Id == ProductBId || item.Name == "Product B1");
    }

    [Fact]
    public async Task StorefrontProducts_StoreBSubdomain_ReturnsOnlyStoreBProducts()
    {
        var response = await _client.GetAsync("/api/storefront/products?subdomain=store-b");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<StorefrontProductDto>>(JsonOptions);
        Assert.NotNull(result);
        Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(ProductBId, result.Items[0].Id);
        Assert.Equal("Product B1", result.Items[0].Name);
        Assert.DoesNotContain(result.Items, item => item.Id == ProductAId || item.Name == "Product A1");
    }

    [Fact]
    public async Task RemoveProduct_StoreAManager_AffectsStorefrontOnly_GlobalCatalogUnchanged()
    {
        SetAuthorization(StoreAUserId);

        var removeResponse = await _client.DeleteAsync($"/api/stores/{StoreAId}/products/{ProductAId}");
        Assert.Equal(HttpStatusCode.NoContent, removeResponse.StatusCode);

        var catalog = await _client.GetAsync("/api/products/catalog");
        Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);
        var catalogProducts = await catalog.Content.ReadFromJsonAsync<PaginatedResponse<ProductCatalogDto>>(JsonOptions);
        Assert.NotNull(catalogProducts);
        Assert.Equal(2, catalogProducts!.Items.Count);
        Assert.Contains(catalogProducts.Items, p => p.Id == ProductAId);

        var barcodeResponse = await _client.GetAsync("/api/products/barcode/9000000000001");
        Assert.Equal(HttpStatusCode.OK, barcodeResponse.StatusCode);
        var product = await barcodeResponse.Content.ReadFromJsonAsync<ProductDto>(JsonOptions);
        Assert.NotNull(product);
        Assert.Equal(ProductAId, product!.Id);

        var storefrontResponse = await _client.GetAsync("/api/storefront/products?subdomain=store-a");
        Assert.Equal(HttpStatusCode.OK, storefrontResponse.StatusCode);
        var storefront = await storefrontResponse.Content.ReadFromJsonAsync<PaginatedResponse<StorefrontProductDto>>(JsonOptions);
        Assert.NotNull(storefront);
        Assert.Empty(storefront.Items);

        var storefrontDetail = await _client.GetAsync($"/api/storefront/products/{ProductAId}?subdomain=store-a");
        Assert.Equal(HttpStatusCode.NotFound, storefrontDetail.StatusCode);

        var storeBStorefront = await _client.GetAsync("/api/storefront/products?subdomain=store-b");
        Assert.Equal(HttpStatusCode.OK, storeBStorefront.StatusCode);
        var storeBProducts = await storeBStorefront.Content.ReadFromJsonAsync<PaginatedResponse<StorefrontProductDto>>(JsonOptions);
        Assert.NotNull(storeBProducts);
        Assert.Single(storeBProducts.Items);
        Assert.Equal(ProductBId, storeBProducts.Items[0].Id);

        SetAuthorization(StoreBUserId);
        var storeBBarcode = await _client.GetAsync("/api/products/barcode/9000000000002");
        Assert.Equal(HttpStatusCode.OK, storeBBarcode.StatusCode);
    }

    [Fact]
    public async Task GetSettings_StoreAUser_OwnStore_ReturnsDefaults()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync($"/api/stores/{StoreAId}/settings");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var settings = await response.Content.ReadFromJsonAsync<StoreSettingsDto>(JsonOptions);
        Assert.NotNull(settings);
        Assert.Equal(StoreAId, settings!.StoreId);
        Assert.True(settings.RequireIndependentApprover);
    }

    [Fact]
    public async Task GetSettings_StoreAUser_CrossStore_ReturnsForbid()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.GetAsync($"/api/stores/{StoreBId}/settings");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetSettings_NoStoreClaim_ReturnsForbid()
    {
        SetAuthorization(UserWithoutStoreId);

        var response = await _client.GetAsync($"/api/stores/{StoreAId}/settings");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PutSettings_Cashier_ReturnsForbidden()
    {
        SetAuthorization(StoreAUserId, role: "Cashier");

        var response = await _client.PutAsJsonAsync(
            $"/api/stores/{StoreAId}/settings",
            new { requireIndependentApprover = false });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PutSettings_ManagerOwnStore_Persists()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.PutAsJsonAsync(
            $"/api/stores/{StoreAId}/settings",
            new { requireIndependentApprover = false });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var settings = await response.Content.ReadFromJsonAsync<StoreSettingsDto>(JsonOptions);
        Assert.NotNull(settings);
        Assert.False(settings!.RequireIndependentApprover);

        var getResponse = await _client.GetAsync($"/api/stores/{StoreAId}/settings");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var persisted = await getResponse.Content.ReadFromJsonAsync<StoreSettingsDto>(JsonOptions);
        Assert.NotNull(persisted);
        Assert.False(persisted!.RequireIndependentApprover);
    }

    [Fact]
    public async Task PutSettings_ManagerCrossStore_ReturnsForbid()
    {
        SetAuthorization(StoreAUserId);

        var response = await _client.PutAsJsonAsync(
            $"/api/stores/{StoreBId}/settings",
            new { requireIndependentApprover = false });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        SetAuthorization(StoreBUserId);
        var storeBResponse = await _client.GetAsync($"/api/stores/{StoreBId}/settings");
        Assert.Equal(HttpStatusCode.OK, storeBResponse.StatusCode);
        var storeBSettings = await storeBResponse.Content.ReadFromJsonAsync<StoreSettingsDto>(JsonOptions);
        Assert.NotNull(storeBSettings);
        Assert.True(storeBSettings!.RequireIndependentApprover);
    }

    // ── #758: "Necesita atención" filter, badge count and resolve ──────

    [Fact]
    public async Task ResolveAttention_StaleReasonOrRaisedAt_Returns409_MissingBody400_FlagKept()
    {
        // #790 P2-1: the resolve names the flag it clears.
        var flaggedId = await FlagStoreBOrderAsync(OrderAttentionReason.DoubleCharge);
        SetAuthorization(StoreBUserId);

        var staleReason = await PostResolveAsync(flaggedId, "RefundRequired");
        var staleTime = await PostResolveAsync(flaggedId, "DoubleCharge", FlagRaisedAt.AddSeconds(-1));
        var noBody = await _client.PostAsync($"/api/storefront/orders/{flaggedId}/attention/resolve", JsonContent.Create(new { }));

        Assert.Equal(HttpStatusCode.Conflict, staleReason.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, staleTime.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noBody.StatusCode);
        await using var context = _fixture.CreateContext();
        Assert.True((await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == flaggedId)).NeedsAttention);
    }

    private static readonly DateTime FlagRaisedAt = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

    private Task<HttpResponseMessage> PostResolveAsync(Guid orderId, string reason = "RefundRequired", DateTime? raisedAt = null) =>
        _client.PostAsJsonAsync($"/api/storefront/orders/{orderId}/attention/resolve",
            new ResolveAttentionRequest { ExpectedReason = reason, ExpectedRaisedAt = new DateTimeOffset(raisedAt ?? FlagRaisedAt) });

    private async Task<Guid> FlagStoreBOrderAsync(OrderAttentionReason reason = OrderAttentionReason.RefundRequired)
    {
        await using var context = _fixture.CreateContext();
        var order = await context.EcommerceOrders.SingleAsync(o => o.StoreId == StoreBId);
        order.RaiseAttention(reason, FlagRaisedAt);
        await context.SaveChangesAsync();
        return order.Id;
    }

    [Fact]
    public async Task NeedsAttention_FilterAndCount_AreStoreScoped()
    {
        var flaggedId = await FlagStoreBOrderAsync();

        SetAuthorization(StoreAUserId);
        var aList = await _client.GetFromJsonAsync<PaginatedResponse<EcommerceOrderDto>>("/api/storefront/orders?needsAttention=true", JsonOptions);
        var aCount = await _client.GetFromJsonAsync<OrderAttentionCountDto>("/api/storefront/orders/attention-count", JsonOptions);
        Assert.NotNull(aList);
        Assert.Empty(aList.Items);
        Assert.Equal(0, aList.TotalCount);
        Assert.Equal(0, aCount!.Count);

        SetAuthorization(StoreBUserId);
        var bList = await _client.GetFromJsonAsync<PaginatedResponse<EcommerceOrderDto>>("/api/storefront/orders?needsAttention=true", JsonOptions);
        var bCount = await _client.GetFromJsonAsync<OrderAttentionCountDto>("/api/storefront/orders/attention-count", JsonOptions);
        var flagged = Assert.Single(bList!.Items);
        Assert.Equal(flaggedId, flagged.Id);
        Assert.True(flagged.NeedsAttention);
        Assert.Equal("RefundRequired", flagged.AttentionReason);
        Assert.Equal(1, bCount!.Count);
    }

    [Fact]
    public async Task ResolveAttention_OtherStoresOrder_Returns404_AndKeepsFlag()
    {
        var flaggedId = await FlagStoreBOrderAsync();
        SetAuthorization(StoreAUserId);

        var response = await PostResolveAsync(flaggedId);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await using var context = _fixture.CreateContext();
        var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == flaggedId);
        Assert.True(order.NeedsAttention);
    }

    [Fact]
    public async Task ResolveAttention_Manager_ResolvesOnce_ThenConflict_CashierForbidden()
    {
        var flaggedId = await FlagStoreBOrderAsync(OrderAttentionReason.InMediation);

        SetAuthorization(StoreBUserId, "Cashier");
        var cashier = await PostResolveAsync(flaggedId, "InMediation");
        Assert.Equal(HttpStatusCode.Forbidden, cashier.StatusCode);

        SetAuthorization(StoreBUserId);
        var first = await PostResolveAsync(flaggedId, "InMediation");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var dto = await first.Content.ReadFromJsonAsync<EcommerceOrderDto>(JsonOptions);
        Assert.False(dto!.NeedsAttention);
        Assert.NotNull(dto.AttentionResolvedAt);

        // Resolving the same, already-resolved flag again is an idempotent 200 (QA, #790).
        var second = await PostResolveAsync(flaggedId, "InMediation");
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        // The first response carries the in-memory value (.NET ticks); the no-op re-reads Postgres
        // (microseconds, Npgsql truncates). Compare at Postgres precision, as SameInstant does.
        var secondResolvedAt = (await second.Content.ReadFromJsonAsync<EcommerceOrderDto>(JsonOptions))!.AttentionResolvedAt;
        Assert.Equal(dto.AttentionResolvedAt!.Value.Ticks / 10, secondResolvedAt!.Value.Ticks / 10);
        var other = await PostResolveAsync(flaggedId, "DoubleCharge");
        Assert.Equal(HttpStatusCode.Conflict, other.StatusCode);

        var count = await _client.GetFromJsonAsync<OrderAttentionCountDto>("/api/storefront/orders/attention-count", JsonOptions);
        Assert.Equal(0, count!.Count);

        await using var context = _fixture.CreateContext();
        var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == flaggedId);
        Assert.Equal(StoreBUserId, order.AttentionResolvedBy);
        Assert.Equal(OrderAttentionReason.InMediation, order.AttentionReason);
    }

    [Fact]
    public async Task AttentionHistory_CashierNeverGetsResolvedBy_ManagerDoes_OtherStore404()
    {
        // #783 (Gonzalo): who resolved a flag is for store admins only, enforced in the API.
        var flaggedId = await FlagStoreBOrderAsync(OrderAttentionReason.InMediation);
        await using (var seed = _fixture.CreateContext())
        {
            var order = await seed.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == flaggedId);
            seed.OrderAttentionHistory.Add(OrderAttentionHistory.Raised(order, OrderAttentionReason.InMediation, "783001", FlagRaisedAt));
            await seed.SaveChangesAsync();
        }

        SetAuthorization(StoreBUserId);
        Assert.Equal(HttpStatusCode.OK, (await PostResolveAsync(flaggedId, "InMediation")).StatusCode);

        SetAuthorization(StoreBUserId, "Cashier");
        var cashier = await _client.GetAsync($"/api/storefront/orders/{flaggedId}/attention-history");
        Assert.Equal(HttpStatusCode.OK, cashier.StatusCode);
        var cashierJson = await cashier.Content.ReadAsStringAsync();
        var cashierRows = JsonSerializer.Deserialize<List<OrderAttentionHistoryDto>>(cashierJson, JsonOptions)!;
        Assert.Equal(new[] { "Resolved", "Raised" }, cashierRows.Select(r => r.Event));
        Assert.All(cashierRows, r => Assert.Null(r.PaymentId));
        Assert.DoesNotContain("paymentId", cashierJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("783001", cashierJson, StringComparison.Ordinal);
        Assert.DoesNotContain("resolvedBy", cashierJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(StoreBUserId.ToString(), cashierJson, StringComparison.OrdinalIgnoreCase);

        SetAuthorization(StoreBUserId);
        var managerRows = await _client.GetFromJsonAsync<List<OrderAttentionHistoryDto>>($"/api/storefront/orders/{flaggedId}/attention-history", JsonOptions);
        Assert.Equal(StoreBUserId, managerRows![0].ResolvedByUserId);
        Assert.False(string.IsNullOrEmpty(managerRows[0].ResolvedByName));
        Assert.Null(managerRows[1].ResolvedByUserId);
        Assert.Equal("783001", managerRows[1].PaymentId);

        SetAuthorization(StoreAUserId);
        var otherStore = await _client.GetAsync($"/api/storefront/orders/{flaggedId}/attention-history");
        Assert.Equal(HttpStatusCode.NotFound, otherStore.StatusCode);
    }

    [Fact]
    public async Task AttentionHistory_UserWithoutStore_ReturnsForbid()
    {
        var flaggedId = await FlagStoreBOrderAsync(OrderAttentionReason.InMediation);
        SetAuthorization(UserWithoutStoreId);

        var response = await _client.GetAsync($"/api/storefront/orders/{flaggedId}/attention-history");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private void SetAuthorization(Guid userId, string role = "Manager")
    {
        Guid? storeId = null;
        string? fullName = null;

        if (userId == StoreAUserId)
        {
            storeId = StoreAId;
            fullName = "Manager A";
        }
        else if (userId == StoreBUserId)
        {
            storeId = StoreBId;
            fullName = "Manager B";
        }

        var token = GenerateTestToken(userId, role, storeId, fullName);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static string GenerateTestToken(Guid userId, string role, Guid? storeId = null, string? fullName = null)
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        const string issuer = "ArggonStores";
        const string audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"test-{userId:N}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (storeId.HasValue)
            claims.Add(new Claim("StoreId", storeId.Value.ToString()));

        if (fullName is not null)
            claims.Add(new Claim("FullName", fullName));

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        if (await context.Stores.AnyAsync())
        {
            return;
        }

        var now = DateTime.UtcNow;

        var category = new Category
        {
            Id = Guid.Parse("66666666-6666-6666-6666-666666666666"),
            Name = "Test Category",
            OwnerType = OwnerType.Store,
            OwnerStoreId = StoreAId
        };

        var categoryB = new Category
        {
            Id = CategoryBId,
            Name = "Store B Category",
            OwnerType = OwnerType.Store,
            OwnerStoreId = StoreBId
        };

        var storeA = new Store(StoreAId, "Store A", "123 Store A Ave", null, null, null, null, null, null, "store-a", now);

        var storeB = new Store(StoreBId, "Store B", "456 Store B Blvd", null, null, null, null, null, null, "store-b", now);

        var userA = new User
        {
            Id = StoreAUserId,
            Username = "manager-a",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager A",
            Role = UserRole.Manager,
            StoreId = StoreAId,
            IsActive = true,
            CreatedAt = now
        };

        var userB = new User
        {
            Id = StoreBUserId,
            Username = "manager-b",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager B",
            Role = UserRole.Manager,
            StoreId = StoreBId,
            IsActive = true,
            CreatedAt = now
        };

        var userWithoutStore = new User
        {
            Id = UserWithoutStoreId,
            Username = "manager-no-store",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager123!"),
            FullName = "Manager Without Store",
            Role = UserRole.Manager,
            StoreId = null,
            IsActive = true,
            CreatedAt = now
        };

        var productA = new Product(ProductAId, "9000000000001", "Product A1", null, UnitType.Unit, 0.10m, category.Id, now, true);
        productA.AssignOwner(StoreAId);

        var productB = new Product(ProductBId, "9000000000002", "Product B1", null, UnitType.Unit, 0.10m, category.Id, now, true);
        productB.AssignOwner(StoreBId);

        var storeProductA = new StoreProduct
        {
            Id = Guid.Parse("77777777-aaaa-aaaa-aaaa-777777777777"),
            StoreId = StoreAId,
            ProductId = ProductAId,
            AddedAt = now,
            IsActive = true
        };

        var storeProductB = new StoreProduct
        {
            Id = Guid.Parse("88888888-bbbb-bbbb-bbbb-888888888888"),
            StoreId = StoreBId,
            ProductId = ProductBId,
            AddedAt = now,
            IsActive = true
        };

        var inventoryA = new StoreInventory(Guid.Parse("79797979-aaaa-aaaa-aaaa-797979797979"), StoreAId, ProductAId, 50m, 5, now);

        var inventoryB = new StoreInventory(Guid.Parse("89898989-bbbb-bbbb-bbbb-898989898989"), StoreBId, ProductBId, 50m, 5, now);

        var priceA = new StoreProductPrice
        {
            Id = Guid.Parse("79797979-cccc-cccc-cccc-797979797979"),
            StoreId = StoreAId,
            ProductId = ProductAId,
            Price = 10.00m,
            UpdatedAt = now
        };

        var priceB = new StoreProductPrice
        {
            Id = Guid.Parse("89898989-cccc-cccc-cccc-898989898989"),
            StoreId = StoreBId,
            ProductId = ProductBId,
            Price = 15.00m,
            UpdatedAt = now
        };

        var saleA = new Sale(Guid.Parse("99999999-aaaa-aaaa-aaaa-999999999999"), Guid.Parse("aaaaaaaa-1111-1111-1111-aaaaaaaa1111"), StoreAId, "SALE-A-001", StoreAUserId, "Manager A", 10.00m, 1.00m, 11.00m, 20.00m, 9.00m, SaleStatus.Completed, now.AddMinutes(-10), null, null)
        {
            Items = [
                new SaleItem(Guid.Parse("10101010-aaaa-aaaa-aaaa-101010101010"), ProductAId, "Product A1", "9000000000001", 10.00m, 1m, 0.10m, null, 10.00m)
            ]
        };

        var saleB = new Sale(Guid.Parse("99999999-bbbb-bbbb-bbbb-999999999999"), Guid.Parse("bbbbbbbb-2222-2222-2222-bbbbbbbb2222"), StoreBId, "SALE-B-001", StoreBUserId, "Manager B", 15.00m, 1.50m, 16.50m, 20.00m, 3.50m, SaleStatus.Completed, now.AddMinutes(-5), null, null)
        {
            Items = [
                new SaleItem(Guid.Parse("20202020-bbbb-bbbb-bbbb-202020202020"), ProductBId, "Product B1", "9000000000002", 15.00m, 1m, 0.10m, null, 15.00m)
            ]
        };

        var orderA = new EcommerceOrder(Guid.Parse("abababab-aaaa-aaaa-aaaa-abababababab"), StoreAId, Guid.Parse("cdcdcdcd-aaaa-aaaa-aaaa-cdcdcdcdcdcd"), "store-a-order-token", "Alice Store A", "alice@store-a.test", null, FulfillmentMethod.Pickup, null, null, null, null, null, null, 10.00m, 1.00m, 11.00m, now.AddMinutes(-20), EcommerceOrderStatus.Paid, PaymentStatus.Paid, now.AddMinutes(-15), now.AddMinutes(-15))
        {
            Items = [
                new EcommerceOrderItem(Guid.Parse("30303030-aaaa-aaaa-aaaa-303030303030"), ProductAId, "Product A1", "9000000000001", 10.00m, 1m, 0.10m, 10.00m, 1.00m, 11.00m)
            ],
            PaymentTransactions = [
                new PaymentTransaction(Guid.Parse("40404040-aaaa-aaaa-aaaa-404040404040"), StoreAId, "MercadoPago", 11.00m, PaymentStatus.Paid, now.AddMinutes(-20), null, null, now.AddMinutes(-15))
            ]
        };

        var orderB = new EcommerceOrder(Guid.Parse("abababab-bbbb-bbbb-bbbb-abababababab"), StoreBId, Guid.Parse("cdcdcdcd-bbbb-bbbb-bbbb-cdcdcdcdcdcd"), "store-b-order-token", "Bob Store B", "bob@store-b.test", null, FulfillmentMethod.Delivery, "456 Store B Blvd", null, "Test City", null, "12345", null, 15.00m, 1.50m, 16.50m, now.AddMinutes(-12), EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now.AddMinutes(-12))
        {
            Items = [
                new EcommerceOrderItem(Guid.Parse("50505050-bbbb-bbbb-bbbb-505050505050"), ProductBId, "Product B1", "9000000000002", 15.00m, 1m, 0.10m, 15.00m, 1.50m, 16.50m)
            ],
            PaymentTransactions = [
                new PaymentTransaction(Guid.Parse("60606060-bbbb-bbbb-bbbb-606060606060"), StoreBId, "MercadoPago", 16.50m, PaymentStatus.Pending, now.AddMinutes(-12), null, null, null)
            ]
        };

        await context.Categories.AddRangeAsync(category, categoryB);
        await context.Stores.AddRangeAsync(storeA, storeB);
        await context.Users.AddRangeAsync(userA, userB, userWithoutStore);
        await context.Products.AddRangeAsync(productA, productB);
        await context.StoreProducts.AddRangeAsync(storeProductA, storeProductB);
        await context.StoreInventories.AddRangeAsync(inventoryA, inventoryB);
        await context.StoreProductPrices.AddRangeAsync(priceA, priceB);
        await context.Sales.AddRangeAsync(saleA, saleB);
        await context.EcommerceOrders.AddRangeAsync(orderA, orderB);
        await context.SaveChangesAsync();
    }
}
