using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Application.DTOs;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class StorefrontProductServiceTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Guid ProductMilkId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProductBananasId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ProductBreadId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ProductInactiveId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid ProductOutOfStockId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid CashierUserId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid StoreId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private const string StoreSubdomain = "newstore1777320395";

    private static readonly Guid DairyCategoryId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ProduceCategoryId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid BakeryCategoryId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    public StorefrontProductServiceTests()
    {
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_Minimum",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"StorefrontProductTestDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();
        await SeedTestDataAsync(context);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    // ── GetProducts ──────────────────────────────────────────────────

    [Fact]
    public async Task GetProducts_ReturnsOnlyActiveInStockProducts()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var items = result.GetProperty("items");

        Assert.Equal(3, items.GetArrayLength());
        Assert.Equal(3, result.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task GetProducts_DefaultPagination_PageSize24()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.Equal(1, result.GetProperty("page").GetInt32());
        Assert.Equal(24, result.GetProperty("pageSize").GetInt32());
    }

    [Fact]
    public async Task GetProducts_WithCustomPageSize_RespectsLimit()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={StoreSubdomain}&pageSize=2&page=1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var items = result.GetProperty("items");
        Assert.Equal(2, items.GetArrayLength());
        Assert.Equal(3, result.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, result.GetProperty("pageSize").GetInt32());
    }

    [Fact]
    public async Task GetProducts_Page2_ReturnsRemainingItems()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={StoreSubdomain}&pageSize=2&page=2");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var items = result.GetProperty("items");
        Assert.Equal(1, items.GetArrayLength());
    }

    [Fact]
    public async Task GetProducts_SearchByName_FiltersResults()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={StoreSubdomain}&search=milk");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var items = result.GetProperty("items");
        Assert.Equal(1, items.GetArrayLength());

        var product = items[0];
        Assert.Equal("Whole Milk 1L", product.GetProperty("name").GetString());
    }

    [Fact]
    public async Task GetProducts_SearchByBarcode_FiltersResults()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={StoreSubdomain}&search=7891234567890");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var items = result.GetProperty("items");
        Assert.Equal(1, items.GetArrayLength());
        Assert.Equal(ProductMilkId.ToString(), items[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task GetProducts_SearchNoMatch_ReturnsEmpty()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={StoreSubdomain}&search=nonexistent");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.Equal(0, result.GetProperty("items").GetArrayLength());
        Assert.Equal(0, result.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task GetProducts_FilterByCategory_ReturnsOnlyCategoryProducts()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={StoreSubdomain}&categoryId={DairyCategoryId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var items = result.GetProperty("items");
        Assert.Equal(1, items.GetArrayLength());
        Assert.Equal("Whole Milk 1L", items[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task GetProducts_OrderedByName()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var items = result.GetProperty("items");

        var names = new List<string>();
        foreach (var item in items.EnumerateArray())
        {
            names.Add(item.GetProperty("name").GetString()!);
        }

        Assert.Equal(names.OrderBy(n => n).ToList(), names);
    }

    [Fact]
    public async Task GetProducts_IsAnonymous_NoAuthRequired()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={StoreSubdomain}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ── GetProductById ───────────────────────────────────────────────

    [Fact]
    public async Task GetProductById_ExistingProduct_ReturnsCorrectDto()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{ProductMilkId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var product = await response.Content.ReadFromJsonAsync<StorefrontProductDto>(JsonOptions);
        Assert.NotNull(product);

        Assert.Equal(ProductMilkId, product.Id);
        Assert.Equal("7891234567890", product.Barcode);
        Assert.Equal("Whole Milk 1L", product.Name);
        Assert.Equal(3.99m, product.Price);
        Assert.Equal(0.10m, product.TaxRate);
        Assert.Equal("Unit", product.UnitType);
        Assert.Equal("Dairy", product.CategoryName);
        Assert.Equal(150m, product.AvailableStock);
        Assert.True(product.InStock);
    }

    [Fact]
    public async Task GetProductById_NonExistentProduct_Returns404()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetProductById_InactiveProduct_Returns404()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{ProductInactiveId}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetProductById_WeighableProduct_ReturnsWeightUnitType()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{ProductBananasId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var product = await response.Content.ReadFromJsonAsync<StorefrontProductDto>(JsonOptions);
        Assert.NotNull(product);
        Assert.Equal("Weight", product.UnitType);
        Assert.Equal("Produce", product.CategoryName);
    }

    [Fact]
    public async Task GetProductById_IsAnonymous_NoAuthRequired()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{ProductMilkId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ── Seed ─────────────────────────────────────────────────────────

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        if (await context.Products.AnyAsync()) return;

        var now = DateTime.UtcNow;

        var dairy = new Category { Id = DairyCategoryId, Name = "Dairy" };
        var produce = new Category { Id = ProduceCategoryId, Name = "Produce" };
        var bakery = new Category { Id = BakeryCategoryId, Name = "Bakery" };
        await context.Categories.AddRangeAsync(dairy, produce, bakery);

        await context.Stores.AddAsync(new Store
        {
            Id = StoreId,
            Name = "Storefront Test Store",
            Address = "789 Marketplace Blvd",
            Subdomain = StoreSubdomain,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        });

        await context.Products.AddRangeAsync(
            new Product
            {
                Id = ProductMilkId,
                Barcode = "7891234567890",
                Name = "Whole Milk 1L",
                CategoryId = DairyCategoryId,
                Price = 3.99m,
                Stock = 150m,
                UnitType = UnitType.Unit,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new Product
            {
                Id = ProductBananasId,
                Barcode = "2001234567890",
                Name = "Bananas",
                CategoryId = ProduceCategoryId,
                Price = 1.29m,
                Stock = 100m,
                UnitType = UnitType.Weight,
                TaxRate = 0.10m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new Product
            {
                Id = ProductBreadId,
                Barcode = "3001234567890",
                Name = "Sourdough Bread",
                CategoryId = BakeryCategoryId,
                Price = 4.50m,
                Stock = 30m,
                UnitType = UnitType.Unit,
                TaxRate = 0.05m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new Product
            {
                Id = ProductInactiveId,
                Barcode = "4001234567890",
                Name = "Discontinued Cheese",
                CategoryId = DairyCategoryId,
                Price = 5.99m,
                Stock = 10m,
                UnitType = UnitType.Unit,
                TaxRate = 0.10m,
                IsActive = false,
                CreatedAt = now,
                UpdatedAt = now
            },
            new Product
            {
                Id = ProductOutOfStockId,
                Barcode = "5001234567890",
                Name = "Organic Apples",
                CategoryId = ProduceCategoryId,
                Price = 3.49m,
                Stock = 0m,
                UnitType = UnitType.Weight,
                TaxRate = 0.05m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            });

        await context.Users.AddAsync(new User
        {
            Id = CashierUserId,
            Username = "cashier1",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
            FullName = "Cashier One",
            Role = UserRole.Cashier,
            StoreId = StoreId,
            IsActive = true,
            CreatedAt = now
        });

        await context.StoreProducts.AddRangeAsync(
            new StoreProduct
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = ProductMilkId,
                AddedAt = now,
                IsActive = true
            },
            new StoreProduct
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = ProductBananasId,
                AddedAt = now,
                IsActive = true
            },
            new StoreProduct
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = ProductBreadId,
                AddedAt = now,
                IsActive = true
            },
            new StoreProduct
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = ProductOutOfStockId,
                AddedAt = now,
                IsActive = true
            });

        await context.StoreInventories.AddRangeAsync(
            new StoreInventory
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = ProductMilkId,
                Stock = 150,
                UpdatedAt = now
            },
            new StoreInventory
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = ProductBananasId,
                Stock = 100,
                UpdatedAt = now
            },
            new StoreInventory
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = ProductBreadId,
                Stock = 30,
                UpdatedAt = now
            },
            new StoreInventory
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = ProductOutOfStockId,
                Stock = 0,
                UpdatedAt = now
            });

        await context.SaveChangesAsync();
    }
}
