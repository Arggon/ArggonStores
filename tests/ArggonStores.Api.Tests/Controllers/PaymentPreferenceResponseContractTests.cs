using System.Text.Json;
using System.Text.Json.Serialization;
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
public class PaymentPreferenceResponseContractTests
{
    private static readonly JsonSerializerOptions ApiOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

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

        Assert.Equal(response.InitPoint, roundTrip.InitPoint);
        Assert.Equal(response.PreferenceId, roundTrip.PreferenceId);
        Assert.Equal(response.PublicKey, roundTrip.PublicKey);
        Assert.DoesNotContain("init_point", json); // snake_case must not leak into the payload
        Assert.Contains("initPoint", json);
    }

    [Fact]
    public void SerializedKeys_AreCaseInsensitiveDeserializable_ByWebDefaults()
    {
        var response = new PaymentPreferenceResponse { InitPoint = "https://mp.example/p", PreferenceId = "p1", PublicKey = "k1" };
        var json = JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true });

        var deserialized = JsonSerializer.Deserialize<PaymentPreferenceResponse>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.Equal(response.InitPoint, deserialized.InitPoint);
    }
}
