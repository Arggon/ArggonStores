using ArggonStores.Application.Common;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Default-enabled <see cref="ITaxPolicy"/> stub for unit tests that build
/// SaleService/CartService/ReceiptService directly (task-flag-disable-taxes):
/// preserves the historical always-compute-IVA behavior those suites were
/// written against. Flag-off behavior is covered by the integration suite
/// (DisabledTaxesTests).
/// </summary>
public sealed class EnabledTaxPolicyStub(bool taxesEnabled = true) : ITaxPolicy
{
    public bool TaxesEnabled { get; init; } = taxesEnabled;

    public static readonly EnabledTaxPolicyStub Instance = new();
}
