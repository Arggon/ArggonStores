using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Privacy;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Privacy;

public sealed class InternationalTransferConsentService : IInternationalTransferConsentService
{
    public const string MissingConsentMessage =
        "Tenés que consentir la transferencia de tus datos personales para continuar. "
        + "Marcá la casilla; si no la ves, recargá la página.";

    public const string OutdatedConsentMessage =
        "El texto del consentimiento para transferir tus datos personales cambió. "
        + "Recargá la página, leelo de nuevo y volvé a marcar la casilla.";

    public const string MissingConsentDetailEn =
        "You have to consent to the transfer of your personal data to continue. "
        + "Tick the box; if you cannot see it, reload the page.";

    public const string OutdatedConsentDetailEn =
        "The text of the consent to the transfer of your personal data changed. "
        + "Reload the page, read it again and tick the box again.";

    private readonly bool _enabled;
    private readonly string _provider;
    private readonly string _country;
    private readonly string _textVersion;
    private readonly string _textSha256;
    private readonly TimeProvider _timeProvider;
    private readonly InternationalTransferConsentConfig _current;

    public InternationalTransferConsentService(IOptions<InternationalTransferOptions> options, TimeProvider? timeProvider = null)
    {
        var value = options.Value;
        _enabled = value.Enabled;
        _provider = value.Provider.Trim();
        _country = value.Country.Trim();
        _textVersion = value.TextVersion.Trim();
        _timeProvider = timeProvider ?? TimeProvider.System;

        var text = InternationalTransferConsentText.Build(_provider, _country);
        _textSha256 = MerchantAgreementDocument.ComputeSha256Hex(text);
        _current = new InternationalTransferConsentConfig
        {
            Enabled = _enabled,
            Provider = _provider,
            Country = _country,
            TextVersion = _textVersion,
            Text = text
        };
    }

    public InternationalTransferConsentConfig Current => _current;

    public DataTransferConsentRejection? Reject(string? consentedTextVersion)
    {
        if (!_enabled)
            return null;

        if (string.IsNullOrWhiteSpace(consentedTextVersion))
            return new DataTransferConsentRejection(DataTransferConsentErrorCodes.Missing, MissingConsentMessage, MissingConsentDetailEn);

        if (!string.Equals(consentedTextVersion.Trim(), _textVersion, StringComparison.Ordinal))
            return new DataTransferConsentRejection(DataTransferConsentErrorCodes.Outdated, OutdatedConsentMessage, OutdatedConsentDetailEn);

        return null;
    }

    public DataTransferConsent? ForCustomer(Guid customerId, string? ipAddress, string? userAgent) =>
        _enabled
            ? DataTransferConsent.ForCustomer(customerId, _provider, _country, _textVersion, _textSha256,
                InternationalTransferConsentText.Locale, Now(), ipAddress, userAgent)
            : null;

    public DataTransferConsent? ForOrder(Guid orderId, Guid storeId, Guid? customerId, string? ipAddress, string? userAgent) =>
        _enabled
            ? DataTransferConsent.ForOrder(orderId, storeId, customerId, _provider, _country, _textVersion, _textSha256,
                InternationalTransferConsentText.Locale, Now(), ipAddress, userAgent)
            : null;

    public DataTransferConsent? ForStore(Guid storeId, string? ipAddress, string? userAgent) =>
        _enabled
            ? DataTransferConsent.ForStore(storeId, _provider, _country, _textVersion, _textSha256,
                InternationalTransferConsentText.Locale, Now(), ipAddress, userAgent)
            : null;

    private DateTime Now() => _timeProvider.GetUtcNow().UtcDateTime;
}
