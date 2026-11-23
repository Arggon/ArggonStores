using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Tests.Common;








public sealed class TestFeatureFlags(bool marketplaceEnabled = true, bool taxesEnabled = true, bool withdrawalRequestsEnabled = false) : IFeatureFlags
{
    public bool IsMarketplaceEnabled { get; init; } = marketplaceEnabled;

    public bool AreTaxesEnabled { get; init; } = taxesEnabled;

    public bool IsWithdrawalRequestsEnabled { get; init; } = withdrawalRequestsEnabled;
}
