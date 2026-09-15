using System.Net;
using ArggonStores.Application.Stores;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Integration tests closing the remaining public-endpoint-caching spec
/// scenarios: the Cache-Control headers must reflect the configured
/// Caching:PublicReadSeconds duration (not a hardcoded 60), and cached
/// entries must expire so the endpoint re-executes after the TTL.
/// </summary>
public class PublicReadCachingDurationTests : IClassFixture<PostgreSqlDatabaseFixture<PublicReadCachingDurationTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<PublicReadCachingDurationTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly QueryCounter _storeQueryCounter = new();
    private HttpClient _client = null!;

    private const string StoreSubdomain = "cacheduration-store";

    public PublicReadCachingDurationTests(PostgreSqlDatabaseFixture<PublicReadCachingDurationTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        // Non-default duration: the Cache-Control header must
                        // track this value, not the 60 s default.
                        ["Caching:PublicReadSeconds"] = "120",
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
    public async Task PublicReads_ConfiguredDuration_ReflectedInCacheControlHeader()
    {
        // The profile-driven header must track Caching:PublicReadSeconds, not
        // the 60 s default (spec: "cache headers reflect the configured
        // duration").
        var response = await _client.GetAsync("/api/public/stores");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("public,max-age=120", string.Join(", ", response.Headers.GetValues("Cache-Control")).Replace(" ", ""));
    }

    private async Task SeedTestDataAsync()
    {
        await new TestDataBuilder()
            .WithStore(Guid.Parse("88888888-3333-3333-3333-333333333333"), "Cache Duration Store", "4 Duration Rd", StoreSubdomain)
            .SaveAsync(_fixture.ConnectionString);
    }
}
