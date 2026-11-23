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
