using System.Text.Json;
using System.Text.Json.Serialization;
using ArggonStores.Shared.Payment;
using ArggonStores.Web.Serialization;
using Xunit;

namespace ArggonStores.Web.Tests.Services;










public class PaymentPreferenceResponseClientContractTests
{
    [Fact]
    public void ApiShapedCamelCasePayload_Deserializes_InitPoint_Bound()
    {

        const string json = """{"initPoint":"https://sandbox.mercadopago.com/checkout/v1/redirect?pref_id=x","preferenceId":"pref-123","publicKey":"public-key-123"}""";

        var deserialized = JsonSerializer.Deserialize<PaymentPreferenceResponse>(json, ClientJsonSerializerOptions.Default);

        Assert.Equal("https://sandbox.mercadopago.com/checkout/v1/redirect?pref_id=x", deserialized.InitPoint);
        Assert.Equal("pref-123", deserialized.PreferenceId);
        Assert.Equal("public-key-123", deserialized.PublicKey);
    }

    [Fact]
    public void ClientOptions_SerializeRequests_WithCamelCaseKeys()
    {


        var request = new PaymentPreferenceRequest { Amount = 123.45m, ExternalReference = "order-1" };

        var json = JsonSerializer.Serialize(request, ClientJsonSerializerOptions.Default);

        Assert.Contains("\"amount\"", json);
        Assert.DoesNotContain("\"Amount\"", json);
    }

    [Fact]
    public void ClientOptions_UseCamelCaseNamingPolicy()
    {


        Assert.Equal(JsonNamingPolicy.CamelCase, ClientJsonSerializerOptions.Default.PropertyNamingPolicy);
        Assert.Equal(JsonUnmappedMemberHandling.Skip, ClientJsonSerializerOptions.Default.UnmappedMemberHandling);
    }
}
