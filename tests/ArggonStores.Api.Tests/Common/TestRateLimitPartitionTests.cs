using ArggonStores.Api.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ArggonStores.Tests.Common;

public sealed class TestRateLimitPartitionTests
    : IClassFixture<PostgreSqlDatabaseFixture<TestRateLimitPartitionTests>>
{
    private readonly PostgreSqlDatabaseFixture<TestRateLimitPartitionTests> _fixture;

    public TestRateLimitPartitionTests(PostgreSqlDatabaseFixture<TestRateLimitPartitionTests> fixture) => _fixture = fixture;

    [Fact]
    public async Task FactoryRegistersTestResolver_AndPartitionHeaderIsAccepted()
    {
        var factory = _fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(_fixture.ConnectionString));
        var resolver = factory.Services.GetRequiredService<IRateLimitPartitionKeyResolver>();
        Assert.Equal("TestRateLimitPartitionKeyResolver", resolver.GetType().Name);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Partition", "diag-1");
        var response = await client.GetAsync("/health");
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}");
    }
}
