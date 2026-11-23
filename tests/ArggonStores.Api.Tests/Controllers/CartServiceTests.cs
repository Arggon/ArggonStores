using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Application.Cart;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Cart;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class CartServiceTests : IClassFixture<PostgreSqlDatabaseFixture<CartServiceTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<CartServiceTests> _fixture;
    private readonly IntegrationTestFactory _factory;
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

    public CartServiceTests(PostgreSqlDatabaseFixture<CartServiceTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new TestingPlatformTenantTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithCartCatalog(StoreId)
            .SaveAsync(_fixture.ConnectionString);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }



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
    public async Task GetCartById_CartLines_IncludeProductUnitType()
    {

        await new TestDataBuilder()
            .WithStoreProduct(StoreId, ProductBananasId)
            .WithInventory(StoreId, ProductBananasId, 100m, 10)
            .WithPrice(StoreId, ProductBananasId, 10m)
            .SaveAsync(_fixture.ConnectionString);

        var createRequest = new CreateOrUpdateCartRequest
        {
            Items =
            [
                new CartLineRequest { ProductId = ProductMilkId, Quantity = 2m },
                new CartLineRequest { ProductId = ProductBananasId, Quantity = 1.5m }
            ]
        };

        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var cart = await createResponse.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(cart);
        Assert.Equal(2, cart.Items.Count);

        var milkLine = cart.Items.Single(i => i.ProductId == ProductMilkId);
        var bananasLine = cart.Items.Single(i => i.ProductId == ProductBananasId);
        Assert.Equal("Unit", milkLine.UnitType);
        Assert.Equal("Weight", bananasLine.UnitType);
        Assert.Equal(2m, milkLine.Quantity);
        Assert.Equal(1.5m, bananasLine.Quantity);

        var getResponse = await _client.GetAsync($"/api/storefront/carts/{cart.Id}?subdomain={StoreSubdomain}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var restored = await getResponse.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(restored);
        Assert.Equal("Unit", restored.Items.Single(i => i.ProductId == ProductMilkId).UnitType);
        Assert.Equal("Weight", restored.Items.Single(i => i.ProductId == ProductBananasId).UnitType);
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



    [Fact]
    public async Task GetCartById_ProductDelistedFromStore_FallsBackToUnit()
    {




        await new TestDataBuilder()
            .WithStoreProduct(StoreId, ProductBananasId)
            .WithInventory(StoreId, ProductBananasId, 100m, 10)
            .WithPrice(StoreId, ProductBananasId, 10m)
            .SaveAsync(_fixture.ConnectionString);

        var createRequest = new CreateOrUpdateCartRequest
        {
            Items =
            [
                new CartLineRequest { ProductId = ProductMilkId, Quantity = 2m },
                new CartLineRequest { ProductId = ProductBananasId, Quantity = 1.5m }
            ]
        };

        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal("Weight", created.Items.Single(i => i.ProductId == ProductBananasId).UnitType);

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            var link = await context.StoreProducts
                .SingleAsync(sp => sp.StoreId == StoreId && sp.ProductId == ProductBananasId);
            link.IsActive = false;
            await context.SaveChangesAsync();
        }

        var getResponse = await _client.GetAsync($"/api/storefront/carts/{created.Id}?subdomain={StoreSubdomain}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var restored = await getResponse.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(restored);


        var bananas = restored.Items.Single(i => i.ProductId == ProductBananasId);
        Assert.Equal("Unit", bananas.UnitType);
        Assert.Equal(1.5m, bananas.Quantity);
        Assert.Equal(15m, bananas.LineSubTotal);
        Assert.Equal(16.5m, bananas.LineTotal);


        Assert.Equal("Unit", restored.Items.Single(i => i.ProductId == ProductMilkId).UnitType);
    }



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


        Assert.Equal(7.98m, item.LineSubTotal);

        Assert.Equal(0.80m, item.LineTaxTotal);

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



        Assert.Equal(12.99m, cart.SubTotal);
        Assert.Equal(0.85m, cart.TaxTotal);
        Assert.Equal(13.84m, cart.Total);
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



    [Fact]
    public async Task UpsertCart_EmptyItems_Returns400()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = []
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.True(root.TryGetProperty("errors", out var errors));
        Assert.True(errors.TryGetProperty("items", out _), "ModelState errors must mention the Items field");
    }

    [Fact]
    public async Task UpsertCart_OverLineCap_Returns400WithTooManyLinesCode()
    {


        var request = new CreateOrUpdateCartRequest
        {
            Items = Enumerable.Range(0, CartService.MaxLinesPerUpsert + 1)
                .Select(_ => new CartLineRequest { ProductId = Guid.NewGuid(), Quantity = 1m })
                .ToList()
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;

        Assert.True(root.TryGetProperty(CartErrorCodes.CodeKey, out var code));
        Assert.Equal(CartErrorCodes.TooManyLines, code.GetString());
        Assert.True(root.TryGetProperty(CartSyncErrorMetadata.MaxLines, out var maxLines));
        Assert.Equal(CartService.MaxLinesPerUpsert, maxLines.GetInt32());
    }

    [Fact]
    public async Task UpsertCart_QuantityOverCap_Returns400WithQuantityTooLargeCode()
    {


        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = CartService.MaxQuantityPerLine + 1 }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;

        Assert.True(root.TryGetProperty(CartErrorCodes.CodeKey, out var code));
        Assert.Equal(CartErrorCodes.QuantityTooLarge, code.GetString());
        Assert.True(root.TryGetProperty(CartSyncErrorMetadata.MaxQuantity, out var maxQuantity));
        Assert.Equal(CartService.MaxQuantityPerLine, maxQuantity.GetDecimal());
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
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("One or more products are unavailable", body);
    }

    [Fact]
    public async Task UpsertCart_MixedAvailableAndUnavailableProducts_PersistsAvailableLinesOnly()
    {



        var request = new CreateOrUpdateCartRequest
        {
            Items =
            [
                new CartLineRequest { ProductId = ProductMilkId, Quantity = 2m },
                new CartLineRequest { ProductId = ProductInactiveId, Quantity = 1m }
            ]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var cart = await response.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(cart);
        var line = Assert.Single(cart.Items);
        Assert.Equal(ProductMilkId, line.ProductId);
        Assert.Equal(2m, line.Quantity);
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
    public async Task UpsertCart_InsufficientStock_Returns400ProblemDetailsWithExtensions()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 6m }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);

        var body = await response.Content.ReadAsStringAsync();
        using var problem = JsonDocument.Parse(body);
        var root = problem.RootElement;

        Assert.Equal(400, root.GetProperty("status").GetInt32());
        Assert.Equal("Insufficient stock for Whole Milk 1L.", root.GetProperty("detail").GetString());
        Assert.Equal("insufficient-stock", root.GetProperty("code").GetString());
        Assert.Equal(ProductMilkId, root.GetProperty("productId").GetGuid());


        Assert.Equal(5m, root.GetProperty("availableQuantity").GetDecimal());
        Assert.Equal(6m, root.GetProperty("requestedQuantity").GetDecimal());
    }

    [Fact]
    public async Task UpsertCart_InsufficientStock_ReportsAdjustToQuantityAsMinOfAvailableAndRequested()
    {




        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 8m }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        using var problem = JsonDocument.Parse(body);
        var root = problem.RootElement;

        Assert.Equal("insufficient-stock", root.GetProperty("code").GetString());
        Assert.Equal(5m, root.GetProperty("availableQuantity").GetDecimal());
        Assert.Equal(8m, root.GetProperty("requestedQuantity").GetDecimal());
        Assert.True(root.GetProperty("availableQuantity").GetDecimal() <= root.GetProperty("requestedQuantity").GetDecimal());
    }

    [Fact]
    public async Task UpsertCart_WeightProduct_InsufficientStock_ReportsAdjustToQuantity()
    {


        await new TestDataBuilder()
            .WithStoreProduct(StoreId, ProductBananasId)
            .WithInventory(StoreId, ProductBananasId, 1.3m, 10)
            .WithPrice(StoreId, ProductBananasId, 10m)
            .SaveAsync(_fixture.ConnectionString);

        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductBananasId, Quantity = 2.5m }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        using var problem = JsonDocument.Parse(body);
        var root = problem.RootElement;

        Assert.Equal("insufficient-stock", root.GetProperty("code").GetString());
        Assert.Equal(ProductBananasId, root.GetProperty("productId").GetGuid());
        Assert.Equal(1.3m, root.GetProperty("availableQuantity").GetDecimal());
        Assert.Equal(2.5m, root.GetProperty("requestedQuantity").GetDecimal());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public async Task UpsertCart_QuantityWithinOrAtStock_IsAccepted(decimal quantity)
    {



        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = quantity }]
        };

        var response = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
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



    [Fact]
    public async Task DeleteCart_AfterOrderCreation_Returns404_CartConsumedByOrder()
    {




        var createRequest = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 2m }]
        };

        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var cart = await createResponse.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(cart);

        var orderResponse = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", new CreateOrderRequest
        {
            CartId = cart.Id,
            CustomerName = "Guest Shopper",
            CustomerEmail = "guest@example.com",
            FulfillmentMethod = "Pickup"
        });
        Assert.Equal(HttpStatusCode.Created, orderResponse.StatusCode);

        var deleteResponse = await _client.DeleteAsync($"/api/storefront/carts/{cart.Id}?subdomain={StoreSubdomain}");
        Assert.Equal(HttpStatusCode.NotFound, deleteResponse.StatusCode);
    }

    [Fact]
    public async Task DeleteCart_ExistingCart_Returns204AndCartIsGone()
    {
        var createRequest = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 1m }]
        };

        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var cart = await createResponse.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(cart);

        var deleteResponse = await _client.DeleteAsync($"/api/storefront/carts/{cart.Id}?subdomain={StoreSubdomain}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        var getResponse = await _client.GetAsync($"/api/storefront/carts/{cart.Id}?subdomain={StoreSubdomain}");
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
    }
}
