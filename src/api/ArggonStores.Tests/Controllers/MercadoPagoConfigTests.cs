using System.Net;
using System.Net.Http.Json;
using ArggonStores.Shared;
using ArggonStores.Application.DTOs;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class MercadoPagoConfigTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    private const string TestPublicKey = "TEST_PUBLIC_KEY_12345";

    public MercadoPagoConfigTests()
    {
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["PosSettings:MercadoPago:PublicKey"] = TestPublicKey,
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"MercadoPagoConfigTestDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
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
