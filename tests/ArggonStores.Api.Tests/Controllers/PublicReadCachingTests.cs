using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;












public class PublicReadCachingTests : IClassFixture<PostgreSqlDatabaseFixture<PublicReadCachingTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<PublicReadCachingTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly QueryCounter _storeQueryCounter = new();
    private readonly QueryCounter _catalogQueryCounter = new();
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private const string ExpectedCacheControl = "public,max-age=60";
    private const string StoreASubdomain = "cachetest-store-a";
    private const string StoreBSubdomain = "cachetest-store-b";
    private const string StoreAName = "Cache Test Store A";
    private const string StoreBName = "Cache Test Store B";

    private static readonly Guid StoreAId = Guid.Parse("88888888-8888-8888-8888-888888888888");
    private static readonly Guid StoreBId = Guid.Parse("88888888-8888-8888-8888-888888888889");
    private static readonly Guid StoreACategoryId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    private static readonly Guid StoreBCategoryId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee1");
    private static readonly Guid StoreAProductId = Guid.Parse("88888888-1111-1111-1111-111111111111");
    private static readonly Guid StoreBProductId = Guid.Parse("88888888-2222-2222-2222-222222222222");

    public PublicReadCachingTests(PostgreSqlDatabaseFixture<PublicReadCachingTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {


                        ["RateLimiting:PublicRead:PermitLimit"] = "1000",
                        ["RateLimiting:PublicRead:WindowSeconds"] = "60"
                    });
                });

                builder.ConfigureServices(services =>
                {





                    services.AddScoped<StoreService>();
                    services.AddScoped<IStoreService>(sp =>
                        new CountingStoreService(sp.GetRequiredService<StoreService>(), _storeQueryCounter));
                    services.AddScoped<StorefrontProductService>();
                    services.AddScoped<IStorefrontProductService>(sp =>
                        new CountingStorefrontProductService(sp.GetRequiredService<StorefrontProductService>(), _catalogQueryCounter));
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task PublicReads_200Responses_IncludePublicCacheControlHeader()
    {
        var responses = new[]
        {
            await _client.GetAsync($"/api/storefront/products?subdomain={StoreASubdomain}"),
            await _client.GetAsync($"/api/storefront/categories?subdomain={StoreASubdomain}"),
            await _client.GetAsync("/api/public/stores"),
            await _client.GetAsync($"/api/public/stores/{StoreASubdomain}")
        };

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.All(responses, response =>
        {
            Assert.True(response.Headers.Contains("Cache-Control"), "200 must carry Cache-Control");




            var cacheControl = string.Join(", ", response.Headers.GetValues("Cache-Control"));
            Assert.Equal(ExpectedCacheControl, cacheControl.Replace(" ", string.Empty));
        });
    }

    [Fact]
    public async Task GetCategories_RepeatedIdenticalRead_ServedFromServerCacheWithoutNewQueries()
    {
        var first = await _client.GetAsync($"/api/storefront/categories?subdomain={StoreASubdomain}");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var storeCallsAfterFirst = _storeQueryCounter.Calls;
        var catalogCallsAfterFirst = _catalogQueryCounter.Calls;
        Assert.Equal(1, storeCallsAfterFirst);
        Assert.Equal(1, catalogCallsAfterFirst);

        var second = await _client.GetAsync($"/api/storefront/categories?subdomain={StoreASubdomain}");
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var categories = await second.Content.ReadFromJsonAsync<List<StorefrontCategoryDto>>(JsonOptions);
        Assert.NotNull(categories);
        Assert.Equal(new[] { "Cache Dairy" }, categories!.Select(c => c.Name).ToArray());



        Assert.Equal(storeCallsAfterFirst, _storeQueryCounter.Calls);
        Assert.Equal(catalogCallsAfterFirst, _catalogQueryCounter.Calls);
    }

    [Fact]
    public async Task GetProducts_RepeatedIdenticalRead_ServedFromServerCacheWithoutNewQueries()
    {
        var first = await _client.GetAsync($"/api/storefront/products?subdomain={StoreASubdomain}");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var storeCallsAfterFirst = _storeQueryCounter.Calls;
        var catalogCallsAfterFirst = _catalogQueryCounter.Calls;
        Assert.Equal(1, storeCallsAfterFirst);
        Assert.Equal(1, catalogCallsAfterFirst);

        var second = await _client.GetAsync($"/api/storefront/products?subdomain={StoreASubdomain}");
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var page = await second.Content.ReadFromJsonAsync<PaginatedResponse<StorefrontProductDto>>(JsonOptions);
        Assert.NotNull(page);
        Assert.Contains(page!.Items, p => p.Name == "Cache Milk");

        Assert.Equal(storeCallsAfterFirst, _storeQueryCounter.Calls);
        Assert.Equal(catalogCallsAfterFirst, _catalogQueryCounter.Calls);
    }

    [Fact]
    public async Task GetPublicStores_RepeatedIdenticalRead_ServedFromServerCacheWithoutNewQueries()
    {
        var first = await _client.GetAsync("/api/public/stores");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var storeCallsAfterFirst = _storeQueryCounter.Calls;
        Assert.Equal(1, storeCallsAfterFirst);

        var second = await _client.GetAsync("/api/public/stores");
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var stores = await second.Content.ReadFromJsonAsync<List<StoreSummaryDto>>(JsonOptions);
        Assert.NotNull(stores);
        Assert.Equal(2, stores!.Count);

        Assert.Equal(storeCallsAfterFirst, _storeQueryCounter.Calls);
    }

    [Fact]
    public async Task GetPublicStoreDetail_RepeatedIdenticalRead_ServedFromServerCacheWithoutNewQueries()
    {
        var first = await _client.GetAsync($"/api/public/stores/{StoreASubdomain}");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var storeCallsAfterFirst = _storeQueryCounter.Calls;
        Assert.Equal(1, storeCallsAfterFirst);

        var second = await _client.GetAsync($"/api/public/stores/{StoreASubdomain}");
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var store = await second.Content.ReadFromJsonAsync<PublicStoreDto>(JsonOptions);
        Assert.NotNull(store);
        Assert.Equal(StoreAName, store!.Name);

        Assert.Equal(storeCallsAfterFirst, _storeQueryCounter.Calls);
    }

    [Fact]
    public async Task GetProducts_UnknownStore_404NotCached_ValidRequestAfterwardsWorks()
    {
        var first = await _client.GetAsync("/api/storefront/products?subdomain=unknown-cache-store");
        var second = await _client.GetAsync("/api/storefront/products?subdomain=unknown-cache-store");

        Assert.Equal(HttpStatusCode.NotFound, first.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, second.StatusCode);



        Assert.Equal(2, _storeQueryCounter.Calls);

        var valid = await _client.GetAsync($"/api/storefront/products?subdomain={StoreASubdomain}");
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);

        var page = await valid.Content.ReadFromJsonAsync<PaginatedResponse<StorefrontProductDto>>(JsonOptions);
        Assert.NotNull(page);
        Assert.Contains(page!.Items, p => p.Name == "Cache Milk");
    }

    [Fact]
    public async Task GetCategories_MissingSubdomain_400NotCached_ValidRequestAfterwardsWorks()
    {
        var first = await _client.GetAsync("/api/storefront/categories");
        var second = await _client.GetAsync("/api/storefront/categories");

        Assert.Equal(HttpStatusCode.BadRequest, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);



        Assert.Equal(0, _storeQueryCounter.Calls);
        Assert.Equal(0, _catalogQueryCounter.Calls);

        var valid = await _client.GetAsync($"/api/storefront/categories?subdomain={StoreASubdomain}");
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);

        var categories = await valid.Content.ReadFromJsonAsync<List<StorefrontCategoryDto>>(JsonOptions);
        Assert.NotNull(categories);
        Assert.Equal(new[] { "Cache Dairy" }, categories!.Select(c => c.Name).ToArray());
    }

    [Fact]
    public async Task GetCategories_DifferentSubdomains_CachedIndependently()
    {
        var firstA = await _client.GetAsync($"/api/storefront/categories?subdomain={StoreASubdomain}");
        var firstB = await _client.GetAsync($"/api/storefront/categories?subdomain={StoreBSubdomain}");

        Assert.Equal(HttpStatusCode.OK, firstA.StatusCode);
        Assert.Equal(HttpStatusCode.OK, firstB.StatusCode);

        var categoriesA = await firstA.Content.ReadFromJsonAsync<List<StorefrontCategoryDto>>(JsonOptions);
        var categoriesB = await firstB.Content.ReadFromJsonAsync<List<StorefrontCategoryDto>>(JsonOptions);

        Assert.Equal(new[] { "Cache Dairy" }, categoriesA!.Select(c => c.Name).ToArray());
        Assert.Equal(new[] { "Cache Bakery" }, categoriesB!.Select(c => c.Name).ToArray());

        var secondA = await _client.GetAsync($"/api/storefront/categories?subdomain={StoreASubdomain}");
        Assert.Equal(HttpStatusCode.OK, secondA.StatusCode);

        var secondCategoriesA = await secondA.Content.ReadFromJsonAsync<List<StorefrontCategoryDto>>(JsonOptions);


        Assert.Equal(new[] { "Cache Dairy" }, secondCategoriesA!.Select(c => c.Name).ToArray());
        Assert.Equal(2, _storeQueryCounter.Calls);
        Assert.Equal(2, _catalogQueryCounter.Calls);
    }

    [Fact]
    public async Task GetPublicStoreDetail_DifferentSubdomains_CachedIndependently()
    {
        var firstA = await _client.GetAsync($"/api/public/stores/{StoreASubdomain}");
        var firstB = await _client.GetAsync($"/api/public/stores/{StoreBSubdomain}");

        Assert.Equal(HttpStatusCode.OK, firstA.StatusCode);
        Assert.Equal(HttpStatusCode.OK, firstB.StatusCode);

        var storeA = await firstA.Content.ReadFromJsonAsync<PublicStoreDto>(JsonOptions);
        var storeB = await firstB.Content.ReadFromJsonAsync<PublicStoreDto>(JsonOptions);

        Assert.Equal(StoreAName, storeA!.Name);
        Assert.Equal(StoreBName, storeB!.Name);

        var secondA = await _client.GetAsync($"/api/public/stores/{StoreASubdomain}");
        Assert.Equal(HttpStatusCode.OK, secondA.StatusCode);

        var secondStoreA = await secondA.Content.ReadFromJsonAsync<PublicStoreDto>(JsonOptions);


        Assert.Equal(StoreAName, secondStoreA!.Name);
        Assert.Equal(2, _storeQueryCounter.Calls);
    }

    [Fact]
    public async Task GetProducts_ErrorResponses_DoNotCarryCacheableCacheControl()
    {




        var notFound = await _client.GetAsync("/api/storefront/products?subdomain=does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
        Assert.Equal("no-store", string.Join(", ", notFound.Headers.GetValues("Cache-Control")).Replace(" ", ""));

        var badRequest = await _client.GetAsync("/api/storefront/products");
        Assert.Equal(HttpStatusCode.BadRequest, badRequest.StatusCode);
        Assert.Equal("no-store", string.Join(", ", badRequest.Headers.GetValues("Cache-Control")).Replace(" ", ""));
    }

    private async Task SeedTestDataAsync()
    {

        var builder = new TestDataBuilder()
            .WithStore(StoreAId, StoreAName, "1 Cache Ave", StoreASubdomain)
            .WithCategory(StoreACategoryId, "Cache Dairy")
            .WithProduct(StoreAProductId, "7111111111119", "Cache Milk", UnitType.Unit, 0.10m, StoreACategoryId, true)
            .WithStoreProduct(StoreAId, StoreAProductId)
            .WithInventory(StoreAId, StoreAProductId, 50m, 0)
            .WithPrice(StoreAId, StoreAProductId, 2.50m)
            .WithStore(StoreBId, StoreBName, "2 Cache Ave", StoreBSubdomain)
            .WithCategory(StoreBCategoryId, "Cache Bakery")
            .WithProduct(StoreBProductId, "7222222222228", "Cache Bread", UnitType.Unit, 0.05m, StoreBCategoryId, true)
            .WithStoreProduct(StoreBId, StoreBProductId)
            .WithInventory(StoreBId, StoreBProductId, 40m, 0)
            .WithPrice(StoreBId, StoreBProductId, 1.50m);

        await builder.SaveAsync(_fixture.ConnectionString);
    }

}
