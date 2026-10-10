using System.Net;
using ArggonStores.Application.Stores;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Integration test for the "cached entries expire" scenario of the public
/// endpoint caching spec: the immediate second request is a cache hit (no
/// store query), and after expiry the next request re-executes the query.
/// <para>
/// Determinism (task-remaining-timing-apitests): the framework's default
/// output-cache store is its internal <c>MemoryOutputCacheStore</c> over a
/// system-clocked <c>MemoryCache</c>, and TTL expiry is enforced by that inner
/// cache (<c>OutputCacheOptions.TimeProvider</c> is internal), so expiry used
/// to be provable only by sleeping past the TTL. This test replaces the
/// <see cref="IOutputCacheStore"/> registration with an equivalent store whose
/// inner <c>MemoryCache</c> runs on a <see cref="FakeTimeProvider"/> — expiry is
/// then driven by <see cref="FakeTimeProvider.Advance"/>, with the HTTP path,
/// the TTL configuration and every assertion unchanged.
/// </para>
/// </summary>
public class PublicReadCachingExpiryTests : IClassFixture<PostgreSqlDatabaseFixture<PublicReadCachingExpiryTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<PublicReadCachingExpiryTests> _fixture;
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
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
                    // AddOutputCache registers its own store with TryAdd; the
                    // last registration wins, so this replacement takes effect.
                    services.RemoveAll<IOutputCacheStore>();
                    services.AddSingleton<IOutputCacheStore>(new FakeClockOutputCacheStore(_clock));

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
        // query. Expiry is driven by advancing the store's fake clock — no
        // wall-clock sleep involved.
        var first = await _client.GetAsync("/api/public/stores");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(1, _storeQueryCounter.Calls);

        var second = await _client.GetAsync("/api/public/stores");
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(1, _storeQueryCounter.Calls);

        _clock.Advance(TimeSpan.FromSeconds(2.5));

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

    /// <summary>
    /// Test stand-in for the framework's internal <c>MemoryOutputCacheStore</c>
    /// with the same registration shape (byte-array entries, absolute TTL from
    /// the policy's expiration, no tags — the public-read policy never calls
    /// <see cref="EvictByTagAsync"/>): the inner <see cref="MemoryCache"/>'s
    /// clock is the test's fake, so entries expire on <c>Advance</c>.
    /// </summary>
    internal sealed class FakeClockOutputCacheStore(FakeTimeProvider clock) : IOutputCacheStore
    {
        private readonly MemoryCache _cache = new(new MemoryCacheOptions
        {
            Clock = new FakeTimeClock(clock)
        });

        public ValueTask<byte[]?> GetAsync(string key, CancellationToken cancellationToken) =>
            ValueTask.FromResult(_cache.Get(key) as byte[]);

        public ValueTask SetAsync(string key, byte[] value, string[]? tags, TimeSpan validFor, CancellationToken cancellationToken)
        {
            _cache.Set(key, value, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = validFor
            });
            return ValueTask.CompletedTask;
        }

        public ValueTask EvictByTagAsync(string tag, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }
}
