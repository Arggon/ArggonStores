using ArggonStores.Shared.Privacy;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Web.Services;

public sealed class InternationalTransferConsent : IInternationalTransferConsent
{
    public const string SectionName = "Features:InternationalTransferConsent";

    public InternationalTransferConsent(IConfiguration configuration)
    {
        var text = configuration[$"{SectionName}:Text"] ?? string.Empty;
        var textVersion = configuration[$"{SectionName}:TextVersion"] ?? string.Empty;
        Current = new InternationalTransferConsentConfig
        {
            Enabled = configuration.GetValue<bool>($"{SectionName}:Enabled")
                && !string.IsNullOrWhiteSpace(text)
                && !string.IsNullOrWhiteSpace(textVersion),
            Provider = configuration[$"{SectionName}:Provider"] ?? string.Empty,
            Country = configuration[$"{SectionName}:Country"] ?? string.Empty,
            TextVersion = textVersion,
            Text = text
        };
    }

    public InternationalTransferConsentConfig Current { get; }
}
