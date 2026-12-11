using ArggonStores.Domain.Entities;

namespace ArggonStores.Application.Privacy;

public static class InternationalTransferConsentText
{
    public const string Template =
        "Consiento expresamente que mis datos personales se transfieran a {Provider}, que aloja ArggonStores en {Country}, "
        + "para que el servicio pueda funcionar (Ley 25.326, art. 12). Podés leer más en la Política de privacidad.";

    public const string ProviderPlaceholder = "{Provider}";

    public const string CountryPlaceholder = "{Country}";

    public const string Locale = MerchantAgreementDocument.LocaleEsAr;

    public const string DefaultProvider = "Hostinger International Ltd.";

    public const string DefaultCountry = "Brasil";

    public const string DefaultTextVersion = "2026-12-11";

    public static string Build(string provider, string country)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(country);
        if (ContainsPlaceholder(provider) || ContainsPlaceholder(country))
        {
            throw new ArgumentException(
                "The provider and the country of the international transfer must not contain a placeholder of the consent text.");
        }

        return Template
            .Replace(ProviderPlaceholder, provider, StringComparison.Ordinal)
            .Replace(CountryPlaceholder, country, StringComparison.Ordinal);
    }

    public static bool ContainsPlaceholder(string value) =>
        value.Contains(ProviderPlaceholder, StringComparison.Ordinal)
        || value.Contains(CountryPlaceholder, StringComparison.Ordinal);
}
