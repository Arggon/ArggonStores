using System.Net;
using System.Net.Http.Json;
using ArggonStores.Shared;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Controllers;

public class MercadoPagoConfigTests : IClassFixture<PostgreSqlDatabaseFixture<MercadoPagoConfigTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<MercadoPagoConfigTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private const string TestPublicKey = "TEST_PUBLIC_KEY_12345";

    public MercadoPagoConfigTests(PostgreSqlDatabaseFixture<MercadoPagoConfigTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["PosSettings:MercadoPago:PublicKey"] = TestPublicKey
                    });
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        await _fixture.ResetDatabaseAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task GetMercadoPagoConfig_WithoutAuth_Returns200WithPublicKey()
    {
        var response = await _client.GetAsync("/api/sales/mercadopago-config");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var config = await response.Content.ReadFromJsonAsync<MercadoPagoConfig>();
        Assert.NotNull(config);
        Assert.Equal(TestPublicKey, config.PublicKey);
    }
}
