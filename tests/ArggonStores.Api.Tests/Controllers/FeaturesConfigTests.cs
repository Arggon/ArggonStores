using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Controllers;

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

    [Fact]
    public async Task GetFeatures_WithDefaultConfiguration_ReportsWithdrawalRequestsEnabled()
    {
        using var factory = CreateFactory(taxesEnabled: null);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/config/features");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(payload.GetProperty("withdrawalRequestsEnabled").GetBoolean());
    }

    [Fact]
    public async Task GetFeatures_WhenWithdrawalRequestsDisabled_ReportsIt()
    {
        using var factory = CreateFactory(taxesEnabled: null, withdrawalRequestsEnabled: false);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/config/features");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(payload.GetProperty("withdrawalRequestsEnabled").GetBoolean());
    }

    [Fact]
    public async Task GetFeatures_ReturnsTheJsonTheWebClientReads()
    {
        using var factory = CreateFactory(taxesEnabled: null, sampleSettings: true);
        using var client = factory.CreateClient();

        var body = await client.GetStringAsync("/api/config/features");

        Assert.Equal(File.ReadAllText(SamplePath()), body);
    }

    private static string SamplePath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ArggonStores.slnx")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory!.FullName, "tests", "ArggonStores.Web.Tests", "Fixtures", "features-config.json");
    }

    private static async Task<bool> GetTaxesEnabledAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/config/features");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Object, payload.ValueKind);
        var taxesEnabled = payload.GetProperty("taxesEnabled");
        Assert.True(
            taxesEnabled.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "taxesEnabled must be a JSON boolean");
        return taxesEnabled.GetBoolean();
    }

    private static WebApplicationFactory<Program> CreateFactory(
        bool? taxesEnabled,
        bool? subscriptionsEnabled = null,
        bool? withdrawalRequestsEnabled = null,
        bool sampleSettings = false)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var testConfig = new Dictionary<string, string?>
                    {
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

                    if (withdrawalRequestsEnabled is not null)
                    {
                        testConfig["Storefront:WithdrawalRequestsEnabled"] = withdrawalRequestsEnabled.Value ? "true" : "false";
                    }

                    if (sampleSettings)
                    {
                        testConfig["Features:Taxes:Enabled"] = "false";
                        testConfig["Features:Marketplace:Enabled"] = "false";
                        testConfig["Privacy:InternationalTransfer:Enabled"] = "true";
                    }

                    config.AddInMemoryCollection(testConfig);
                });
            });
    }
}
