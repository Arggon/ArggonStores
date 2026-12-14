using System.Text.Json;
using ArggonStores.Shared.Features;
using ArggonStores.Web.Serialization;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Web.Services;

public static class FeaturesConfigReader
{
    private static readonly JsonSerializerOptions Options = new(ClientJsonSerializerOptions.Default)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

    public static FeaturesConfigResponse Parse(ReadOnlySpan<byte> utf8Json, IConfigurationBuilder configuration)
    {
        var features = JsonSerializer.Deserialize<FeaturesConfigResponse>(utf8Json, Options)
            ?? throw new JsonException("The features response is null.");

        var consent = features.InternationalTransferConsent;
        var settings = new Dictionary<string, string?>
        {
            ["Features:InternationalTransferConsent:Enabled"] = consent.Enabled ? "true" : "false"
        };

        foreach (var (value, key) in new[]
                 {
                     (consent.Provider, "Provider"),
                     (consent.Country, "Country"),
                     (consent.TextVersion, "TextVersion"),
                     (consent.Text, "Text")
                 })
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                settings[$"Features:InternationalTransferConsent:{key}"] = value;
            }
        }

        configuration.AddInMemoryCollection(settings);
        return features;
    }
}
