namespace ArggonStores.Application.Privacy;

public sealed class InternationalTransferOptions
{
    public const string SectionName = "Privacy:InternationalTransfer";

    public bool Enabled { get; set; } = true;

    public string Provider { get; set; } = InternationalTransferConsentText.DefaultProvider;

    public string Country { get; set; } = InternationalTransferConsentText.DefaultCountry;

    public string TextVersion { get; set; } = InternationalTransferConsentText.DefaultTextVersion;
}
