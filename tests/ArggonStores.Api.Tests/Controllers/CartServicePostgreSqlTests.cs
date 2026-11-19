using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Application.Cart;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// PostgreSQL-backed counterpart to <see cref="CartServiceTests"/>. Hosts the
/// UpsertCart update test that exercises the relational RemoveRange + re-add
/// pattern, which EF InMemory cannot handle. Uses the shared per-class
/// PostgreSQL fixture + factory + <see cref="TestDataBuilder"/>.
/// </summary>
public class CartServicePostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<CartServicePostgreSqlTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<CartServicePostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Guid ProductMilkId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProductBreadId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid StoreId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private const string StoreSubdomain = "newstore1777320395";

    public CartServicePostgreSqlTests(PostgreSqlDatabaseFixture<CartServicePostgreSqlTests> fixture)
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

        // Make the RowVersion race deterministic: arm a synchronization barrier so
        // both requests rendezvous at SaveChanges (after each has read the now-stale
        // RowVersion) before either commits. Without this the two requests may not
        // genuinely overlap and both could succeed (both 200), making the test flaky.
        var gate = Assert.IsType<CartUpsertGate>(
            _factory.Services.GetRequiredService<ICartUpsertBarrier>());
        gate.Arm(participants: 2);

        try
        {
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
        finally
        {
            gate.Disarm();
        }
    }

    // ── UpsertCart – Concurrency Token ─────────────────────────────

    [Fact]
    public async Task UpsertCart_UpdateExistingCart_BumpsConcurrencyToken()
    {
        var createRequest = new CreateOrUpdateCartRequest
        {
            CustomerEmail = "tokenbump@example.com",
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 1m }]
        };

        var createResponse = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", createRequest);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var createdCart = await createResponse.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        Assert.NotNull(createdCart);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var tokenBefore = await context.EcommerceCarts
            .Where(c => c.Id == createdCart.Id)
            .Select(c => c.Version)
            .SingleAsync();

        var updateRequest = new CreateOrUpdateCartRequest
        {
            CartId = createdCart.Id,
            CustomerEmail = "tokenbump@example.com",
            Items = [new CartLineRequest { ProductId = ProductMilkId, Quantity = 2m }]
        };

        var updateResponse = await _client.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", updateRequest);
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var tokenAfter = await context.EcommerceCarts
            .Where(c => c.Id == createdCart.Id)
            .Select(c => c.Version)
            .SingleAsync();

        Assert.NotEqual(tokenBefore, tokenAfter);
    }
}
