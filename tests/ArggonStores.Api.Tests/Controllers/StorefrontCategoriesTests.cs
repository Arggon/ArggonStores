using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Integration tests for the anonymous storefront categories endpoint (spec
/// storefront-category-filter — "Anonymous categories endpoint") and for the
/// CategoryId carried by storefront products ("Products carry their category id").
/// </summary>
public class StorefrontCategoriesTests : IClassFixture<PostgreSqlDatabaseFixture<StorefrontCategoriesTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<StorefrontCategoriesTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private const string StoreSubdomain = "newstore1777320395";
    private const string InactiveStoreSubdomain = "closedcatstore1777320395";

    private static readonly Guid InactiveStoreId = Guid.Parse("99999999-9999-9999-9999-999999999999");

    private static readonly Guid DairyCategoryId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ProduceCategoryId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid BakeryCategoryId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid EmptyCategoryId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid OrphanProductId = Guid.Parse("66666666-1111-1111-1111-111111111111");

    public StorefrontCategoriesTests(PostgreSqlDatabaseFixture<StorefrontCategoriesTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();

        // Storefront catalog plus a category with no active products in the store:
        // an active product exists but is not linked to the store, and an
        // inactive product is linked to the store. Neither may surface its category.
        await new TestDataBuilder()
            .WithStorefrontCatalog()
            .WithCategory(EmptyCategoryId, "Empty Category")
            .WithProduct(OrphanProductId, "6001234567890", "Orphan Product", UnitType.Unit, 0.10m, EmptyCategoryId, true)
            .WithProduct(Guid.Parse("66666666-2222-2222-2222-222222222222"), "6001234567891", "Inactive Store Product", UnitType.Unit, 0.10m, EmptyCategoryId, false)
            .WithStoreProduct(TestDataBuilder.StoreId, Guid.Parse("66666666-2222-2222-2222-222222222222"))
            .WithInactiveStore(InactiveStoreId, "Closed Categories Store", "3 Closed Blvd", InactiveStoreSubdomain)
            .SaveAsync(_fixture.ConnectionString);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    [Fact]
    public async Task GetCategories_AnonymousRequest_ReturnsOnlyCategoriesWithActiveProducts()
    {
        var response = await _client.GetAsync($"/api/storefront/categories?subdomain={StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var categories = await response.Content.ReadFromJsonAsync<List<StorefrontCategoryDto>>(JsonOptions);

        Assert.NotNull(categories);
        Assert.Equal(3, categories!.Count);
        Assert.All(categories, c => Assert.NotEqual(EmptyCategoryId, c.Id));
        Assert.Equal(
            new[] { "Bakery", "Dairy", "Produce" },
            categories.Select(c => c.Name).ToArray());
        Assert.Contains(categories, c => c.Id == DairyCategoryId);
        Assert.Contains(categories, c => c.Id == ProduceCategoryId);
        Assert.Contains(categories, c => c.Id == BakeryCategoryId);
    }

    [Fact]
    public async Task GetCategories_UnknownSubdomain_ReturnsNotFound()
    {
        var response = await _client.GetAsync("/api/storefront/categories?subdomain=does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetCategories_InactiveStore_ReturnsNotFound()
    {
        var response = await _client.GetAsync($"/api/storefront/categories?subdomain={InactiveStoreSubdomain}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetCategories_WithoutSubdomain_ReturnsBadRequest()
    {
        var response = await _client.GetAsync("/api/storefront/categories");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetProducts_EachProductIncludesCategoryId()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<StorefrontProductDto>>(JsonOptions);

        Assert.NotNull(result);
        var byName = result!.Items.ToDictionary(p => p.Name);

        Assert.Equal(DairyCategoryId, byName["Whole Milk 1L"].CategoryId);
        Assert.Equal(ProduceCategoryId, byName["Bananas"].CategoryId);
        Assert.Equal(BakeryCategoryId, byName["Sourdough Bread"].CategoryId);
    }
}
