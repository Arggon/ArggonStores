using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Integration tests for the uniform unknown-store contract on the anonymous
/// storefront product endpoints (spec storefront-unknown-store-contract): an
/// unknown or inactive store must 404 instead of an empty catalog page, and a
/// missing subdomain must be a client error (400). A valid active store keeps
/// the empty-page 200 behavior.
/// </summary>
public class StorefrontProductsContractTests : IClassFixture<PostgreSqlDatabaseFixture<StorefrontProductsContractTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<StorefrontProductsContractTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Guid EmptyCatalogStoreId = Guid.Parse("88888888-8888-8888-8888-888888888888");
    private static readonly Guid InactiveStoreId = Guid.Parse("88888888-9999-9999-9999-999999999999");
    private const string EmptyCatalogStoreSubdomain = "emptystore1777320395";
    private const string InactiveStoreSubdomain = "closedstore1777320395";

    public StorefrontProductsContractTests(PostgreSqlDatabaseFixture<StorefrontProductsContractTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();

        // An active store with no linked products (empty catalog) and an
        // inactive store, for the uniform unknown-store contract on the
        // anonymous storefront product endpoints.
        await new TestDataBuilder()
            .WithStore(EmptyCatalogStoreId, "Empty Catalog Store", "1 Empty Shelf St", EmptyCatalogStoreSubdomain)
            .WithInactiveStore(InactiveStoreId, "Closed Store", "2 Closed Blvd", InactiveStoreSubdomain)
            .SaveAsync(_fixture.ConnectionString);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    [Fact]
    public async Task GetProducts_UnknownSubdomain_ReturnsNotFound()
    {
        var response = await _client.GetAsync("/api/storefront/products?subdomain=does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetProducts_InactiveStore_ReturnsNotFound()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={InactiveStoreSubdomain}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetProducts_WithoutSubdomain_ReturnsBadRequest()
    {
        var response = await _client.GetAsync("/api/storefront/products");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetProducts_ActiveStoreWithEmptyCatalog_ReturnsEmptyPage()
    {
        var response = await _client.GetAsync($"/api/storefront/products?subdomain={EmptyCatalogStoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse<StorefrontProductDto>>(JsonOptions);

        Assert.NotNull(result);
        Assert.Empty(result!.Items);
        Assert.Equal(0, result.TotalCount);
    }

    [Fact]
    public async Task GetProductById_WithoutSubdomain_ReturnsBadRequest()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetProductById_UnknownSubdomain_ReturnsNotFound()
    {
        var response = await _client.GetAsync($"/api/storefront/products/{Guid.NewGuid()}?subdomain=does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
