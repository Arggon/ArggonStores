using System.Net;
using ArggonStores.Application.Stores;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Integration test for the "cached entries expire" scenario of the public
/// endpoint caching spec: with a 1-second TTL the immediate second request is
/// a cache hit (no store query), and after expiry the next request
/// re-executes the query.
/// </summary>
public class PublicReadCachingExpiryTests : IClassFixture<PostgreSqlDatabaseFixture<PublicReadCachingExpiryTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<PublicReadCachingExpiryTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly QueryCounter _storeQueryCounter = new();
    private HttpClient _client = null!;

    private const string StoreSubdomain = "cacheexpiry-store";

    public PublicReadCachingExpiryTests(PostgreSqlDatabaseFixture<PublicReadCachingExpiryTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Caching:PublicReadSeconds"] = "2",
                        ["RateLimiting:PublicRead:PermitLimit"] = "1000",
                        ["RateLimiting:PublicRead:WindowSeconds"] = "60"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    services.AddScoped<StoreService>();
                    services.AddScoped<IStoreService>(sp =>
                        new CountingStoreService(sp.GetRequiredService<StoreService>(), _storeQueryCounter));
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
    public async Task PublicReads_CachedEntry_ExpiresAfterConfiguredDuration()
    {
        // TTL is 2 seconds: the immediate second request is a cache hit (no
        // store query), and after expiry the third request re-executes the
        // query. The 2.5 s delay leaves a full second of scheduling slack over
        // the TTL so CI jitter cannot turn this into a false red.
        var first = await _client.GetAsync("/api/public/stores");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(1, _storeQueryCounter.Calls);

        var second = await _client.GetAsync("/api/public/stores");
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(1, _storeQueryCounter.Calls);

        await Task.Delay(2500);

        var third = await _client.GetAsync("/api/public/stores");
        Assert.Equal(HttpStatusCode.OK, third.StatusCode);
        Assert.Equal(2, _storeQueryCounter.Calls);
    }

    private async Task SeedTestDataAsync()
    {
        await new TestDataBuilder()
            .WithStore(Guid.Parse("88888888-4444-4444-4444-444444444444"), "Cache Expiry Store", "5 Expiry Ln", StoreSubdomain)
            .SaveAsync(_fixture.ConnectionString);
    }
}
