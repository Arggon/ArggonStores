using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Tests.Common;

/// <summary>
/// Deterministic <see cref="IFeatureFlags"/> stub for tests that build cart
/// states or register component DI directly (task-flag-disable-taxes). Defaults
/// to the production defaults (both flags on) so existing suites keep their
/// historical behavior; individual tests flip a flag via the optional
/// constructor arguments.
/// </summary>
public sealed class TestFeatureFlags(bool marketplaceEnabled = true, bool taxesEnabled = true, bool withdrawalRequestsEnabled = false) : IFeatureFlags
{
    public bool IsMarketplaceEnabled { get; init; } = marketplaceEnabled;

    public bool AreTaxesEnabled { get; init; } = taxesEnabled;

    public bool IsWithdrawalRequestsEnabled { get; init; } = withdrawalRequestsEnabled;
}
