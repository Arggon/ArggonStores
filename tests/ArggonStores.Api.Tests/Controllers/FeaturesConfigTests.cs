using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Anonymous feature-flag config endpoint (bug-taxes-flag-wasm-blind): the Blazor
/// WASM bootstrap fetches <c>GET /api/config/features</c> before building its host
/// because the browser cannot read environment variables, so this endpoint is the
/// only channel that carries the operator's effective
/// <c>Features:Taxes:Enabled</c> to the client. Pins both the value (backed by
/// <c>ITaxPolicy</c>/configuration) and the wire contract (camelCase
/// <c>taxesEnabled</c>) that the bootstrap's manual JSON parse depends on.
/// </summary>
/// <remarks>
/// The endpoint touches no database, so it follows the
/// PaymentPreferenceResponseContractTests pattern: a bare
/// <see cref="WebApplicationFactory{TEntryPoint}"/> host in the <c>Testing</c>
/// environment (no DB access at startup) instead of the PostgreSQL fixture.
/// </remarks>
public class FeaturesConfigTests
{
    [Fact]
    public async Task GetFeatures_WhenTaxesDisabled_ReturnsTaxesEnabledFalse()
    {
        using var factory = CreateFactory(taxesEnabled: false);
        using var client = factory.CreateClient();

        var payload = await GetTaxesEnabledAsync(client);

        Assert.False(payload);
    }

    [Fact]
    public async Task GetFeatures_WithDefaultConfiguration_ReturnsTaxesEnabledTrue()
    {
        using var factory = CreateFactory(taxesEnabled: null);
        using var client = factory.CreateClient();

        var payload = await GetTaxesEnabledAsync(client);

        Assert.True(payload);
    }

    /// <summary>
    /// #973 Slice 2 regression: global StoreAccessGateFilter must not 500 on this
    /// anonymous, no-DB endpoint even when Billing:SubscriptionsEnabled is true
    /// (filter DI must not pull PosDbContext before the AllowAnonymous short-circuit).
    /// </summary>
    [Fact]
    public async Task GetFeatures_WhenSubscriptionsEnabled_StillReturnsOkAnonymously()
    {
        using var factory = CreateFactory(taxesEnabled: true, subscriptionsEnabled: true);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/config/features");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(payload.GetProperty("taxesEnabled").GetBoolean());
    }

    private static async Task<bool> GetTaxesEnabledAsync(HttpClient client)
    {
        // Anonymous on purpose: the endpoint must be reachable without auth or
        // the WASM bootstrap could never read it.
        var response = await client.GetAsync("/api/config/features");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Object, payload.ValueKind);
        // The exact key the Web/Program.cs bootstrap reads; a rename here must
        // fail this test, not silently strand the client on its wwwroot default.
        var taxesEnabled = payload.GetProperty("taxesEnabled");
        Assert.True(
            taxesEnabled.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "taxesEnabled must be a JSON boolean");
        return taxesEnabled.GetBoolean();
    }

    private static WebApplicationFactory<Program> CreateFactory(
        bool? taxesEnabled,
        bool? subscriptionsEnabled = null)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var testConfig = new Dictionary<string, string?>
                    {
                        // Never touched in the Testing environment; only needed so
                        // the host configuration is complete.
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=unused;Username=unused;Password=unused"
                    };
                    if (taxesEnabled is not null)
                    {
                        testConfig["Features:Taxes:Enabled"] = taxesEnabled.Value ? "true" : "false";
                    }

                    if (subscriptionsEnabled is not null)
                    {
                        testConfig["Billing:SubscriptionsEnabled"] = subscriptionsEnabled.Value ? "true" : "false";
                    }

                    config.AddInMemoryCollection(testConfig);
                });
            });
    }
}
