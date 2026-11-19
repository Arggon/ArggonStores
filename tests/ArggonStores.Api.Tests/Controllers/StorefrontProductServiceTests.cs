using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Application.Common;
using ArggonStores.Shared;
using ArggonStores.Tests.Common;

namespace ArggonStores.Tests.Controllers;

public class StorefrontProductServiceTests : IClassFixture<PostgreSqlDatabaseFixture<StorefrontProductServiceTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<StorefrontProductServiceTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Guid ProductMilkId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProductBananasId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ProductInactiveId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private const string StoreSubdomain = "newstore1777320395";

    private static readonly Guid DairyCategoryId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    public StorefrontProductServiceTests(PostgreSqlDatabaseFixture<StorefrontProductServiceTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder().WithStorefrontCatalog().SaveAsync(_fixture.ConnectionString);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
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

    // bug-issue-82: hostile page values coming from manipulated/shared URLs must
    // be clamped server-side instead of overflowing the SKIP offset into a 500.
    [Fact]
    public async Task GetProducts_IntMaxPage_ClampedInsteadOfServerError()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={StoreSubdomain}&page=2147483647&pageSize=100");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.Equal(Pagination.MaxPage, result.GetProperty("page").GetInt32());
        Assert.Equal(0, result.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task GetProducts_PageAboveMax_ClampedToMaxPage()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={StoreSubdomain}&page=999999");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        Assert.Equal(Pagination.MaxPage, result.GetProperty("page").GetInt32());
        Assert.Equal(0, result.GetProperty("items").GetArrayLength());
    }

    // ── GetProductById ───────────────────────────────────────────────

    [Fact]
    public async Task GetProductById_ExistingProduct_ReturnsCorrectDto()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{ProductMilkId}?subdomain={StoreSubdomain}");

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
        var response = await _client.GetAsync($"/api/storefront/products/{Guid.NewGuid()}?subdomain={StoreSubdomain}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetProductById_InactiveProduct_Returns404()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{ProductInactiveId}?subdomain={StoreSubdomain}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetProductById_WeighableProduct_ReturnsWeightUnitType()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{ProductBananasId}?subdomain={StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var product = await response.Content.ReadFromJsonAsync<StorefrontProductDto>(JsonOptions);
        Assert.NotNull(product);
        Assert.Equal("Weight", product.UnitType);
        Assert.Equal("Produce", product.CategoryName);
    }

    [Fact]
    public async Task GetProductById_IsAnonymous_NoAuthRequired()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{ProductMilkId}?subdomain={StoreSubdomain}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
