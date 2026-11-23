using ArggonStores.Application.Common;

namespace ArggonStores.Tests.Common;








public sealed class EnabledTaxPolicyStub(bool taxesEnabled = true) : ITaxPolicy
{
    public bool TaxesEnabled { get; init; } = taxesEnabled;

    public static readonly EnabledTaxPolicyStub Instance = new();
}
