using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Federation;
using ArggonStores.Shared.Federation;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Controllers;

public class PublicControllerTests : IClassFixture<PostgreSqlDatabaseFixture<PublicControllerTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<PublicControllerTests> _fixture;

    public PublicControllerTests(PostgreSqlDatabaseFixture<PublicControllerTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder().WithStorefrontCatalog().SaveAsync(_fixture.ConnectionString);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private HttpClient CreateClient(string? currencySymbol, string? currencyCode)
    {
        var factory = new IntegrationTestFactory(_fixture.ConnectionString).WithWebHostBuilder(builder =>
        {
            if (currencySymbol is not null)
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["PosSettings:CurrencySymbol"] = currencySymbol,
                        ["PosSettings:CurrencyCode"] = currencyCode
                    });
                });
            }
        });

        return factory.CreateClient();
    }

    [Fact]
    public async Task GetBySubdomain_ReturnsCurrencyFromPosSettings()
    {
        using var client = CreateClient("₡", "CRC");

        var response = await client.GetAsync($"/api/public/stores/{TestDataBuilder.StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var store = await response.Content.ReadFromJsonAsync<PublicStoreDto>();
        Assert.NotNull(store);
        Assert.Equal("₡", store.CurrencySymbol);
        Assert.Equal("CRC", store.CurrencyCode);
    }

    [Fact]
    public async Task GetBySubdomain_WithoutConfiguredPosSettings_ReturnsDefaultCurrency()
    {
        using var client = CreateClient(null, null);

        var response = await client.GetAsync($"/api/public/stores/{TestDataBuilder.StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("$", json.RootElement.GetProperty("currencySymbol").GetString());
        Assert.Equal("ARS", json.RootElement.GetProperty("currencyCode").GetString());
    }

    [Fact]
    public async Task GetBySubdomain_WithUnknownSubdomain_ReturnsNotFound()
    {
        using var client = CreateClient(null, null);

        var response = await client.GetAsync("/api/public/stores/no-such-store");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetBySubdomain_WithFooterMessage_ReturnsFooterMessage()
    {
        await using (var context = _fixture.CreateContext())
        {
            await context.Stores
                .Where(s => s.Subdomain == TestDataBuilder.StoreSubdomain)
                .ExecuteUpdateAsync(s => s.SetProperty(st => st.FooterMessage, "Directo de nuestra finca."));
        }

        using var client = CreateClient(null, null);

        var response = await client.GetAsync($"/api/public/stores/{TestDataBuilder.StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var store = await response.Content.ReadFromJsonAsync<PublicStoreDto>();
        Assert.NotNull(store);
        Assert.Equal("Directo de nuestra finca.", store.FooterMessage);
    }

    [Fact]
    public async Task GetBySubdomain_WithoutFooterMessage_ReturnsNullFooterMessage()
    {
        await using (var context = _fixture.CreateContext())
        {
            await context.Stores
                .Where(s => s.Subdomain == TestDataBuilder.StoreSubdomain)
                .ExecuteUpdateAsync(s => s.SetProperty(st => st.FooterMessage, (string?)null));
        }

        using var client = CreateClient(null, null);

        var response = await client.GetAsync($"/api/public/stores/{TestDataBuilder.StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.TryGetProperty("footerMessage", out var footerMessage));
        Assert.Equal(JsonValueKind.Null, footerMessage.ValueKind);
    }


    [Fact]
    public async Task GetBySubdomain_WithoutSettingsRow_ReportsBothCapabilitiesEnabled()
    {
        using var client = CreateClient(null, null);

        var response = await client.GetAsync($"/api/public/stores/{TestDataBuilder.StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var store = await response.Content.ReadFromJsonAsync<PublicStoreDto>();
        Assert.NotNull(store);
        Assert.True(store.DeliveryEnabled);
        Assert.True(store.MercadoPagoEnabled);
    }

    [Fact]
    public async Task GetBySubdomain_WithDeliveryDisabled_ReportsDeliveryDisabled()
    {
        await using (var context = _fixture.CreateContext())
        {
            var settings = new ArggonStores.Domain.Entities.StoreSettings(Guid.NewGuid(), TestDataBuilder.StoreId);
            settings.UpdateDeliveryEnabled(false);
            context.StoreSettings.Add(settings);
            await context.SaveChangesAsync();
        }

        using var client = CreateClient(null, null);

        var response = await client.GetAsync($"/api/public/stores/{TestDataBuilder.StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var store = await response.Content.ReadFromJsonAsync<PublicStoreDto>();
        Assert.NotNull(store);
        Assert.False(store.DeliveryEnabled);
    }

    [Fact]
    public async Task GetBySubdomain_WithMercadoPagoEnabledAndConfigured_ReportsMercadoPagoEnabled()
    {
        await using (var context = _fixture.CreateContext())
        {
            var settings = new ArggonStores.Domain.Entities.StoreSettings(Guid.NewGuid(), TestDataBuilder.StoreId);
            settings.UpdateMercadoPagoCredentials(
                enabled: true,
                accessTokenEncrypted: "encrypted-token",
                publicKey: "APP_USR-public-key",
                webhookSecretEncrypted: null,
                mode: "prod",
                collectorId: null,
                userId: null,
                refreshTokenEncrypted: null);
            context.StoreSettings.Add(settings);
            await context.SaveChangesAsync();
        }

        using var client = CreateClient(null, null);

        var response = await client.GetAsync($"/api/public/stores/{TestDataBuilder.StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var store = await response.Content.ReadFromJsonAsync<PublicStoreDto>();
        Assert.NotNull(store);
        Assert.True(store.MercadoPagoEnabled);
    }

    [Fact]
    public async Task GetBySubdomain_WithMercadoPagoDisabled_ReportsMercadoPagoDisabled()
    {
        await using (var context = _fixture.CreateContext())
        {
            var settings = new ArggonStores.Domain.Entities.StoreSettings(Guid.NewGuid(), TestDataBuilder.StoreId);
            settings.UpdateMercadoPagoCredentials(
                enabled: false,
                accessTokenEncrypted: "encrypted-token",
                publicKey: "APP_USR-public-key",
                webhookSecretEncrypted: null,
                mode: "prod",
                collectorId: null,
                userId: null,
                refreshTokenEncrypted: null);
            context.StoreSettings.Add(settings);
            await context.SaveChangesAsync();
        }

        using var client = CreateClient(null, null);

        var response = await client.GetAsync($"/api/public/stores/{TestDataBuilder.StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var store = await response.Content.ReadFromJsonAsync<PublicStoreDto>();
        Assert.NotNull(store);
        Assert.False(store.MercadoPagoEnabled);
    }

    [Fact]
    public async Task FederatedStore_RegisterSyncAndPublicEndpoints_PersistUpdateAndExposeCuit()
    {
        using var factory = new IntegrationTestFactory(_fixture.ConnectionString).WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["CloudFederation:AllowPrivateNetworkUrls"] = "false"
                });
            });
        });
        using var client = factory.CreateClient();

        var registerResponse = await client.PostAsJsonAsync("/api/federation/register", new RegisterFederatedStoreRequest
        {
            StoreName = "Almacén Federal",
            Subdomain = "almacen-federal",
            PublicStorefrontUrl = "https://fed.ejemplo.com/storefront/almacen-federal",
            Address = "San Martín 250",
            Email = "contacto@almacen-federal.test",
            Cuit = "30-71234567-1"
        });
        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);
        var registered = await registerResponse.Content.ReadFromJsonAsync<RegisterFederatedStoreResponse>();
        Assert.NotNull(registered);

        await using (var context = _fixture.CreateContext())
        {
            var persisted = await context.FederatedStores.SingleAsync(x => x.InstanceId == registered!.InstanceId);
            Assert.Equal("30712345671", persisted.Cuit);
        }

        using var syncWithoutCuit = new HttpRequestMessage(HttpMethod.Put, $"/api/federation/stores/{registered!.InstanceId}/catalog")
        {
            Content = JsonContent.Create(new SyncFederatedCatalogRequest
            {
                SchemaVersion = FederatedCatalogSync.SchemaVersion,
                StoreName = "Almacén Federal",
                Address = "San Martín 250",
                Items = []
            })
        };
        syncWithoutCuit.Headers.Add(HttpCloudFederationClient.FederationKeyHeader, registered.ApiKey);
        var syncKeepResponse = await client.SendAsync(syncWithoutCuit);
        Assert.Equal(HttpStatusCode.OK, syncKeepResponse.StatusCode);

        using var syncWithNewCuit = new HttpRequestMessage(HttpMethod.Put, $"/api/federation/stores/{registered.InstanceId}/catalog")
        {
            Content = JsonContent.Create(new SyncFederatedCatalogRequest
            {
                SchemaVersion = FederatedCatalogSync.SchemaVersion,
                StoreName = "Almacén Federal",
                Address = "San Martín 250",
                Cuit = "20-12345678-6",
                Items = []
            })
        };
        syncWithNewCuit.Headers.Add(HttpCloudFederationClient.FederationKeyHeader, registered.ApiKey);
        var syncUpdateResponse = await client.SendAsync(syncWithNewCuit);
        Assert.Equal(HttpStatusCode.OK, syncUpdateResponse.StatusCode);

        var storesResponse = await client.GetAsync("/api/public/stores");
        Assert.Equal(HttpStatusCode.OK, storesResponse.StatusCode);
        var summaries = await storesResponse.Content.ReadFromJsonAsync<List<StoreSummaryDto>>();
        Assert.NotNull(summaries);
        var fedSummary = Assert.Single(summaries!, s => s.Subdomain == "almacen-federal");
        Assert.True(fedSummary.IsFederated);
        Assert.Equal("20123456786", fedSummary.Cuit);

        var detailResponse = await client.GetAsync("/api/public/stores/almacen-federal");
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detail = await detailResponse.Content.ReadFromJsonAsync<PublicStoreDto>();
        Assert.NotNull(detail);
        Assert.True(detail!.IsFederated);
        Assert.Equal("https://fed.ejemplo.com/storefront/almacen-federal", detail.ExternalStorefrontUrl);
        Assert.Equal("20123456786", detail.Cuit);
        Assert.Equal("contacto@almacen-federal.test", detail.Email);
        Assert.Equal("San Martín 250", detail.Address);
    }

    [Fact]
    public async Task FederatedStore_WithoutCuit_PublicEndpointsReturnNullCuitGracefully()
    {
        await using (var context = _fixture.CreateContext())
        {
            context.FederatedStores.Add(new FederatedStore(
                id: Guid.NewGuid(),
                instanceId: Guid.NewGuid(),
                storeName: "Despensa Sin Cuit",
                subdomain: "despensa-sin-cuit",
                publicStorefrontUrl: "https://legacy.ejemplo.com/storefront/despensa-sin-cuit",
                address: "Belgrano 10",
                apiKeyHash: new string('a', 64),
                nowUtc: DateTime.UtcNow,
                email: "hola@despensa-sin-cuit.test",
                cuit: null));
            await context.SaveChangesAsync();
        }

        using var client = CreateClient(null, null);

        var storesResponse = await client.GetAsync("/api/public/stores");
        Assert.Equal(HttpStatusCode.OK, storesResponse.StatusCode);
        var summaries = await storesResponse.Content.ReadFromJsonAsync<List<StoreSummaryDto>>();
        var fedSummary = Assert.Single(summaries!, s => s.Subdomain == "despensa-sin-cuit");
        Assert.True(fedSummary.IsFederated);
        Assert.Null(fedSummary.Cuit);

        var detailResponse = await client.GetAsync("/api/public/stores/despensa-sin-cuit");
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detail = await detailResponse.Content.ReadFromJsonAsync<PublicStoreDto>();
        Assert.NotNull(detail);
        Assert.True(detail!.IsFederated);
        Assert.Null(detail.Cuit);
        Assert.Equal("Despensa Sin Cuit", detail.Name);
        Assert.Equal("Belgrano 10", detail.Address);
        Assert.Equal("hola@despensa-sin-cuit.test", detail.Email);
    }
}
