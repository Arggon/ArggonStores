using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ArggonStores.Shared.Payment;
using Xunit;

namespace ArggonStores.Api.Tests.Controllers;

/// <summary>
/// Contract test: the storefront payment-preference payload must serialize with
/// camelCase keys matching <see cref="PaymentPreferenceResponse"/> so the Blazor
/// WASM client (camelCase naming policy, case-insensitive) deserializes InitPoint
/// correctly. Regression guard for the snake_case anonymous-object payload that
/// silently produced an empty InitPoint on the client (issue #287 smoke test).
/// </summary>
/// <remarks>
/// The options under test are the REAL options the API registers via
/// <c>AddJsonOptions</c> in <c>Program.cs</c>, resolved from a
/// <see cref="WebApplicationFactory{TEntryPoint}"/> host (<c>IOptions{Mvc.JsonOptions}</c>)
/// — not a hand-rolled copy that can drift while production breaks (task-issue-41).
/// </remarks>
public class PaymentPreferenceResponseContractTests
{
    private static readonly JsonSerializerOptions ApiOptions = ResolveRealApiJsonOptions();

    /// <summary>
    /// Boots the API host in the <c>Testing</c> environment (no DB access at
    /// startup) and resolves the exact <see cref="JsonSerializerOptions"/>
    /// ASP.NET Core MVC uses for controller input/output.
    /// </summary>
    private static JsonSerializerOptions ResolveRealApiJsonOptions()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    // Never touched in the Testing environment; only needed so
                    // the host configuration is complete.
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=unused;Username=unused;Password=unused"
                    });
                });
            });

        return factory.Services.GetRequiredService<IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>()
            .Value.JsonSerializerOptions;
    }

    [Fact]
    public void Serializes_WithCamelCaseKeys_MatchingClientDeserialization()
    {
        var response = new PaymentPreferenceResponse
        {
            InitPoint = "https://sandbox.mercadopago.com/checkout/v1/redirect?pref_id=x",
            PreferenceId = "pref-123",
            PublicKey = "public-key-123"
        };

        var json = JsonSerializer.Serialize(response, ApiOptions);
        var roundTrip = JsonSerializer.Deserialize<PaymentPreferenceResponse>(json, ApiOptions);

        Assert.Equal(response.InitPoint, roundTrip!.InitPoint);
        Assert.Equal(response.PreferenceId, roundTrip.PreferenceId);
        Assert.Equal(response.PublicKey, roundTrip.PublicKey);
        Assert.DoesNotContain("init_point", json); // snake_case must not leak into the payload
        Assert.Contains("\"initPoint\"", json);
    }

    [Fact]
    public void SerializedKeys_AreCaseInsensitiveDeserializable_ByWebDefaults()
    {
        var response = new PaymentPreferenceResponse { InitPoint = "https://mp.example/p", PreferenceId = "p1", PublicKey = "k1" };
        var json = JsonSerializer.Serialize(response, ApiOptions);

        // Simulates a lenient client (web defaults + PropertyNameCaseInsensitive)
        // reading the API payload.
        var lenientClientOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true
        };
        var deserialized = JsonSerializer.Deserialize<PaymentPreferenceResponse>(json, lenientClientOptions);

        Assert.Equal(response.InitPoint, deserialized!.InitPoint);
    }

    [Fact]
    public void RealApiOptions_UseCamelCaseNamingPolicy_AndStringEnums()
    {
        // Pins the configuration itself: if someone changes the API's wire
        // format, this test documents it explicitly instead of drifting.
        Assert.Equal(JsonNamingPolicy.CamelCase, ApiOptions.PropertyNamingPolicy);
        Assert.Contains(ApiOptions.Converters, c => c is JsonStringEnumConverter);
    }
}
