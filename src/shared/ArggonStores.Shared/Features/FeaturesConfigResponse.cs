using ArggonStores.Shared.Privacy;

namespace ArggonStores.Shared.Features;

public sealed record FeaturesConfigResponse(
    bool TaxesEnabled,
    bool WithdrawalRequestsEnabled,
    bool MarketplaceEnabled,
    bool StorefrontEnabled,
    string DeploymentMode,
    InternationalTransferConsentConfig InternationalTransferConsent);
