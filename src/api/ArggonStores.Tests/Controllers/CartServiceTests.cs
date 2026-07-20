using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared;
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

public class CartServiceTests : IAsyncLifetime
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
    private static readonly Guid StoreId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private const string StoreSubdomain = "newstore1777320395";

    private static readonly Guid DairyCategoryId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ProduceCategoryId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid BakeryCategoryId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    public CartServiceTests()
    {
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
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"CartTestDb_{Guid.NewGuid()}";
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

    // ── GetCartById ──────────────────────────────────────────────────

    [Fact]
    public async Task GetCartById_ExistingCart_ReturnsPublicCartDto()
    {
        var createRequest = new CreateOrUpdateCartRequest
        {
            Items =
            [
                new CartLineRequest { ProductId = ProductMilkId, Quantity = 2m },
                new CartLineRequest { ProductId = ProductBreadId, Quantity = 1m }
            ]
        };

        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var createdCart = await createResponse.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(createdCart);

        var getResponse = await _client.GetAsync($"/api/storefront/carts/{createdCart.Id}?subdomain={StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var cart = await getResponse.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(cart);
        Assert.Equal(createdCart.Id, cart.Id);
        Assert.Equal(2, cart.Items.Count);
    }

    [Fact]
    public async Task GetCartById_NonExistentCart_Returns404()
    {
        var response = await _client.GetAsync($"/api/storefront/carts/{Guid.NewGuid()}?subdomain={StoreSubdomain}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetCartById_IsAnonymous_NoAuthRequired()
    {
        var response = await _client.GetAsync($"/api/storefront/carts/{Guid.NewGuid()}?subdomain={StoreSubdomain}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ── UpsertCart – Create ──────────────────────────────────────────

    [Fact]
    public async Task UpsertCart_CreateNewCart_Returns201WithCorrectTotals()
    {
        var request = new CreateOrUpdateCartRequest
        {
            CustomerEmail = "test@example.com",
            Items =
            [
                new CartLineRequest { ProductId = ProductMilkId, Quantity = 2m }
            ]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var cart = await response.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(cart);
        Assert.NotEqual(Guid.Empty, cart.Id);
        Assert.Single(cart.Items);

        var item = cart.Items[0];
        Assert.Equal(ProductMilkId, item.ProductId);
        Assert.Equal("Whole Milk 1L", item.ProductName);
        Assert.Equal("7891234567890", item.Barcode);
        Assert.Equal(3.99m, item.UnitPrice);
        Assert.Equal(2m, item.Quantity);
        Assert.Equal(0.10m, item.TaxRate);

        // lineSubtotal = 3.99 * 2 = 7.98
        Assert.Equal(7.98m, item.LineSubTotal);
        // lineTax = 7.98 * 0.10 = 0.80 (rounded)
        Assert.Equal(0.80m, item.LineTaxTotal);
        // lineTotal = 7.98 + 0.80 = 8.78
        Assert.Equal(8.78m, item.LineTotal);

        Assert.Equal(7.98m, cart.SubTotal);
        Assert.Equal(0.80m, cart.TaxTotal);
        Assert.Equal(8.78m, cart.Total);
    }

    [Fact]
    public async Task UpsertCart_MultipleItems_CalculatesTotalsCorrectly()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items =
            [
                new CartLineRequest { ProductId = ProductMilkId, Quantity = 1m },
                new CartLineRequest { ProductId = ProductBreadId, Quantity = 2m }
            ]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var cart = await response.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(cart);
        Assert.Equal(2, cart.Items.Count);

        // Milk: 3.99 * 1 = 3.99, tax = 0.40, total = 4.39
        // Bread: 4.50 * 2 = 9.00, tax = 0.45, total = 9.45
        Assert.Equal(12.99m, cart.SubTotal);
        Assert.Equal(0.85m, cart.TaxTotal);
        Assert.Equal(13.84m, cart.Total);
    }

    // ── UpsertCart – Update ──────────────────────────────────────────

    [Fact(Skip = "InMemory provider cannot handle RemoveRange + re-add pattern in UpsertCart")]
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
    public async Task UpsertCart_UpdateNonExistentCartId_Returns404()
    {
        var request = new CreateOrUpdateCartRequest
        {
            CartId = Guid.NewGuid(),
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 1m }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ── UpsertCart – Validation ──────────────────────────────────────

    [Fact]
    public async Task UpsertCart_EmptyItems_Returns400()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = []
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpsertCart_UnavailableProduct_Returns400()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductInactiveId, Quantity = 1m }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpsertCart_InsufficientStock_Returns400()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 9999m }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpsertCart_ZeroQuantity_Returns400()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 0m }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpsertCart_NegativeQuantity_Returns400()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = -1m }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpsertCart_NonExistentProduct_Returns400()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = Guid.NewGuid(), Quantity = 1m }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpsertCart_OutOfStockProduct_Returns400()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductOutOfStockId, Quantity = 1m }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpsertCart_IsAnonymous_NoAuthRequired()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 1m }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task UpsertCart_WithSubdomainQuery_AssociatesCartWithStore()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 1m }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var cart = await response.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(cart);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var storedCart = await context.EcommerceCarts.AsNoTracking().SingleAsync(c => c.Id == cart.Id);

        Assert.Equal(StoreId, storedCart.StoreId);
    }

    [Fact]
    public async Task UpsertCart_WithSubdomainQueryOnHttpRequestMessage_AssociatesCartWithStore()
    {
        using var requestMessage = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/carts?subdomain={StoreSubdomain}")
        {
            Content = JsonContent.Create(new CreateOrUpdateCartRequest
            {
                Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 1m }]
            })
        };

        var response = await _client.SendAsync(requestMessage);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task UpsertCart_WithUnknownSubdomain_Returns404()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 1m }]
        };

        var response = await _client.PostAsJsonAsync("/api/storefront/carts?subdomain=missing-store", request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UpsertCart_ProductOutsideStoreCatalog_Returns400()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductBananasId, Quantity = 1m }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpsertCart_UsesStoreInventoryForStockValidation()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 6m }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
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
            Name = "New Store",
            Address = "123 Storefront Ave",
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
                UnitType = UnitType.Weight,
                TaxRate = 0.05m,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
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
                ProductId = ProductBreadId,
                AddedAt = now,
                IsActive = true
            });

        await context.StoreInventories.AddRangeAsync(
            new StoreInventory
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = ProductMilkId,
                Stock = 5m,
                MinStock = 10,
                UpdatedAt = now
            },
            new StoreInventory
            {
                Id = Guid.NewGuid(),
                StoreId = StoreId,
                ProductId = ProductBreadId,
                Stock = 100m,
                MinStock = 10,
                UpdatedAt = now
            });

        await context.SaveChangesAsync();
    }
}
