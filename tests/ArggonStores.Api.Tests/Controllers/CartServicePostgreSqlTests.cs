using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// PostgreSQL-backed counterpart to <see cref="CartServiceTests"/>. Hosts the
/// UpsertCart update test that exercises the relational RemoveRange + re-add
/// pattern, which EF InMemory cannot handle. Shares the "postgres" collection
/// fixture with the other PostgreSQL-backed test classes.
/// </summary>
[Collection(PostgreSqlContainerFixture.CollectionName)]
public class CartServicePostgreSqlTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly string _connectionString;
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
    private static readonly Guid StoreId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private const string StoreSubdomain = "newstore1777320395";

    private static readonly Guid DairyCategoryId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ProduceCategoryId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid BakeryCategoryId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    public CartServicePostgreSqlTests(PostgreSqlContainerFixture fixture)
    {
        _connectionString = fixture.GetConnectionString($"cart_postgres_{Guid.NewGuid():N}");
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["ConnectionStrings:DefaultConnection"] = _connectionString
                    });
                });

                builder.ConfigureServices(services =>
                {
                    // In Testing env, AddInfrastructure skips the Npgsql DbContext — register it against the shared PostgreSQL container
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseNpgsql(_connectionString));
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.MigrateAsync();
        await SeedTestDataAsync(context);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    // ── UpsertCart – Update ──────────────────────────────────────────

    [Fact]
    public async Task UpsertCart_UpdateExistingCart_Returns200WithUpdatedItems()
    {
        var createRequest = new CreateOrUpdateCartRequest
        {
            CustomerEmail = "update@example.com",
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 1m }]
        };

        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", createRequest);
        var createdCart = await createResponse.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(createdCart);

        var updateRequest = new CreateOrUpdateCartRequest
        {
            CartId = createdCart.Id,
            CustomerEmail = "updated@example.com",
            Items =
            [
                new CartLineRequest { ProductId = ProductMilkId, Quantity = 3m }
            ]
        };

        var updateResponse = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", updateRequest);

        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var updatedCart = await updateResponse.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(updatedCart);
        Assert.Equal(createdCart.Id, updatedCart.Id);
        Assert.Single(updatedCart.Items);
        Assert.Equal(ProductMilkId, updatedCart.Items[0].ProductId);
        Assert.Equal(3m, updatedCart.Items[0].Quantity);

        // Milk: 3.99 * 3 = 11.97, tax = 1.20 (11.97 * 0.10), total = 13.17
        Assert.Equal(11.97m, updatedCart.SubTotal);
        Assert.Equal(1.20m, updatedCart.TaxTotal);
        Assert.Equal(13.17m, updatedCart.Total);
    }

    [Fact]
    public async Task UpsertCart_UpdateInsufficientStock_KeepsPreviousItems()
    {
        var createRequest = new CreateOrUpdateCartRequest
        {
            CustomerEmail = "atomic@example.com",
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 1m }]
        };

        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var createdCart = await createResponse.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(createdCart);

        var updateRequest = new CreateOrUpdateCartRequest
        {
            CartId = createdCart.Id,
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 6m }]
        };

        var updateResponse = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", updateRequest);

        Assert.Equal(HttpStatusCode.BadRequest, updateResponse.StatusCode);

        var fetchedCart = await _client.GetFromJsonAsync<PublicCartDto>($"/api/storefront/carts/{createdCart.Id}?subdomain={StoreSubdomain}", JsonOptions);
        Assert.NotNull(fetchedCart);
        var item = Assert.Single(fetchedCart.Items);
        Assert.Equal(ProductMilkId, item.ProductId);
        Assert.Equal(1m, item.Quantity);
        Assert.Equal(createdCart.SubTotal, fetchedCart.SubTotal);
        Assert.Equal(createdCart.TaxTotal, fetchedCart.TaxTotal);
        Assert.Equal(createdCart.Total, fetchedCart.Total);
    }

    [Fact]
    public async Task UpsertCart_ConcurrentUpserts_OneSucceedsOneFails()
    {
        var createRequest = new CreateOrUpdateCartRequest
        {
            CustomerEmail = "concurrent@example.com",
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 1m }]
        };

        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var createdCart = await createResponse.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(createdCart);

        var requestX = new CreateOrUpdateCartRequest
        {
            CartId = createdCart.Id,
            CustomerEmail = "concurrent@example.com",
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 2m }]
        };

        var requestY = new CreateOrUpdateCartRequest
        {
            CartId = createdCart.Id,
            CustomerEmail = "concurrent@example.com",
            Items = [new CartLineRequest { ProductId = ProductBreadId, Quantity = 1m }]
        };

        var taskX = _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", requestX);
        var taskY = _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", requestY);

        await Task.WhenAll(taskX, taskY);

        var responseX = await taskX;
        var responseY = await taskY;

        var statuses = new[] { responseX.StatusCode, responseY.StatusCode };
        Assert.Contains(HttpStatusCode.OK, statuses);
        Assert.Contains(HttpStatusCode.Conflict, statuses);

        var fetchedCart = await _client.GetFromJsonAsync<PublicCartDto>($"/api/storefront/carts/{createdCart.Id}?subdomain={StoreSubdomain}", JsonOptions);
        Assert.NotNull(fetchedCart);
        Assert.Single(fetchedCart.Items);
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

        await context.Stores.AddAsync(new Store(StoreId, "New Store", "123 Storefront Ave", null, null, null, null, null, null, StoreSubdomain, now));

        await context.Products.AddRangeAsync(
            new Product(ProductMilkId, "7891234567890", "Whole Milk 1L", null, UnitType.Unit, 0.10m, DairyCategoryId, now, true),
            new Product(ProductBananasId, "2001234567890", "Bananas", null, UnitType.Weight, 0.10m, ProduceCategoryId, now, true),
            new Product(ProductBreadId, "3001234567890", "Sourdough Bread", null, UnitType.Unit, 0.05m, BakeryCategoryId, now, true),
            new Product(ProductInactiveId, "4001234567890", "Discontinued Cheese", null, UnitType.Unit, 0.10m, DairyCategoryId, now, false),
            new Product(ProductOutOfStockId, "5001234567890", "Organic Apples", null, UnitType.Weight, 0.05m, ProduceCategoryId, now, true));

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
                ProductId = ProductBreadId,
                AddedAt = now,
                IsActive = true
            });

        await context.StoreInventories.AddRangeAsync(
            new StoreInventory(Guid.NewGuid(), StoreId, ProductMilkId, 5m, 10, now),
            new StoreInventory(Guid.NewGuid(), StoreId, ProductBreadId, 100m, 10, now));

        await context.StoreProductPrices.AddRangeAsync(
            new StoreProductPrice
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = ProductMilkId,
                Price = 3.99m,
                UpdatedAt = now
            },
            new StoreProductPrice
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = ProductBreadId,
                Price = 4.50m,
                UpdatedAt = now
            });

        await context.SaveChangesAsync();
    }
}
