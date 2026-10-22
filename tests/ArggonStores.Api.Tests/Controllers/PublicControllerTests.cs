using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Integration tests for <c>GET /api/public/stores/{subdomain}</c>: the public
/// store payload must expose <c>currencySymbol</c>/<c>currencyCode</c> taken from
/// <c>PosSettings</c> (issue #272). Asserts both a configured override and the
/// built-in defaults (<c>$</c>/<c>ARS</c>).
/// </summary>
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

    // Footer message mapping (issue #275, task 3.2): the public store payload must
    // expose footerMessage when the store has one, and null otherwise.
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
        // Arrange explicitly: do not rely on the seeded store's FooterMessage
        // default (issue #69). Writing null here keeps this test hermetic even
        // if the seed data or another test's arrangement changes.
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

    // ── Commerce capability flags (spec store-commerce-capabilities-140) ──

    [Fact]
    public async Task GetBySubdomain_WithoutSettingsRow_ReportsBothCapabilitiesEnabled()
    {
        using var client = CreateClient(null, null);

        var response = await client.GetAsync($"/api/public/stores/{TestDataBuilder.StoreSubdomain}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var store = await response.Content.ReadFromJsonAsync<PublicStoreDto>();
        Assert.NotNull(store);
        Assert.True(store.DeliveryEnabled);
        // A store that never configured per-store MercadoPago keeps today's
        // fail-open default (the payment-preference endpoint has the final say).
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
}
