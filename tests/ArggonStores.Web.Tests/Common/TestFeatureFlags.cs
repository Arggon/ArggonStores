using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Tests.Common;

public sealed class TestFeatureFlags(
    bool marketplaceEnabled = true,
    bool taxesEnabled = true,
    bool withdrawalRequestsEnabled = false,
    bool storefrontEnabled = true,
    bool selfHosted = false) : IFeatureFlags
{
    public bool IsMarketplaceEnabled { get; init; } = marketplaceEnabled;

    public bool IsStorefrontEnabled { get; init; } = storefrontEnabled;

    public bool IsSelfHosted { get; init; } = selfHosted;

    public bool AreTaxesEnabled { get; init; } = taxesEnabled;

    public bool IsWithdrawalRequestsEnabled { get; init; } = withdrawalRequestsEnabled;
}
