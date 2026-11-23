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














public class PaymentPreferenceResponseContractTests
{
    private static readonly JsonSerializerOptions ApiOptions = ResolveRealApiJsonOptions();






    private static JsonSerializerOptions ResolveRealApiJsonOptions()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, config) =>
                {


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
        Assert.DoesNotContain("init_point", json);
        Assert.Contains("\"initPoint\"", json);
    }

    [Fact]
    public void SerializedKeys_AreCaseInsensitiveDeserializable_ByWebDefaults()
    {
        var response = new PaymentPreferenceResponse { InitPoint = "https://mp.example/p", PreferenceId = "p1", PublicKey = "k1" };
        var json = JsonSerializer.Serialize(response, ApiOptions);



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


        Assert.Equal(JsonNamingPolicy.CamelCase, ApiOptions.PropertyNamingPolicy);
        Assert.Contains(ApiOptions.Converters, c => c is JsonStringEnumConverter);
    }
}
