using System.Text.Json;
using System.Text.Json.Serialization;
using ArggonStores.Shared.Payment;
using ArggonStores.Web.Serialization;
using Xunit;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// Client-side half of the payment-preference wire contract (task-issue-41):
/// the Blazor WASM client must deserialize the payload the API actually
/// produces (camelCase keys, per <c>AddJsonOptions</c> in the API's
/// <c>Program.cs</c>) using the REAL client options instance
/// (<see cref="ClientJsonSerializerOptions.Default"/>), not a test-local copy.
/// Regression guard for the snake_case payload that silently produced an empty
/// InitPoint (issue #287).
/// </summary>
public class PaymentPreferenceResponseClientContractTests
{
    [Fact]
    public void ApiShapedCamelCasePayload_Deserializes_InitPoint_Bound()
    {
        // Exact shape the API produces with its real options: camelCase keys.
        const string json = """{"initPoint":"https://sandbox.mercadopago.com/checkout/v1/redirect?pref_id=x","preferenceId":"pref-123","publicKey":"public-key-123"}""";

        var deserialized = JsonSerializer.Deserialize<PaymentPreferenceResponse>(json, ClientJsonSerializerOptions.Default);

        Assert.Equal("https://sandbox.mercadopago.com/checkout/v1/redirect?pref_id=x", deserialized.InitPoint);
        Assert.Equal("pref-123", deserialized.PreferenceId);
        Assert.Equal("public-key-123", deserialized.PublicKey);
    }

    [Fact]
    public void ClientOptions_SerializeRequests_WithCamelCaseKeys()
    {
        // Requests the client sends (e.g. PaymentPreferenceRequest bodies) must
        // also be camelCase so the API's case-sensitive-by-policy bindings match.
        var request = new PaymentPreferenceRequest { Amount = 123.45m, ExternalReference = "order-1" };

        var json = JsonSerializer.Serialize(request, ClientJsonSerializerOptions.Default);

        Assert.Contains("\"amount\"", json);
        Assert.DoesNotContain("\"Amount\"", json);
    }

    [Fact]
    public void ClientOptions_UseCamelCaseNamingPolicy()
    {
        // Pins the configuration itself so a silent change to the client's wire
        // handling fails here instead of breaking production undetected.
        Assert.Equal(JsonNamingPolicy.CamelCase, ClientJsonSerializerOptions.Default.PropertyNamingPolicy);
        Assert.Equal(JsonUnmappedMemberHandling.Skip, ClientJsonSerializerOptions.Default.UnmappedMemberHandling);
    }
}
