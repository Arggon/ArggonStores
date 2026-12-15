using ArggonStores.Web.Helpers;

namespace ArggonStores.Web.Tests.Helpers;

public class StorefrontPricingTest
{
    public static TheoryData<decimal, decimal, bool, decimal> FinalPriceCases => new()
    {
        { 4850m, 0.21m, true, 5868.50m },
        { 4850m, 0.21m, false, 4850m },
        { 4.9m, 0.21m, true, 5.93m },
        { 100m, 0.105m, true, 110.50m },
        { 100m, 0m, true, 100m },
        { 0.05m, 0.21m, true, 0.06m },
    };

    public static TheoryData<decimal, decimal> OneUnitCases => new()
    {
        { 4850m, 0.21m },
        { 1290m, 0.21m },
        { 399.99m, 0.105m },
    };

    [Theory]
    [MemberData(nameof(FinalPriceCases))]
    public void FinalPrice_AppliesIvaOnlyWhenTaxesEnabled(decimal net, decimal rate, bool enabled, decimal expected)
    {
        Assert.Equal(expected, StorefrontPricing.FinalPrice(net, rate, enabled));
    }

    [Theory]
    [MemberData(nameof(OneUnitCases))]
    public void FinalPrice_ForOneUnit_MatchesServerChargedLineTotal(decimal net, decimal rate)
    {
        static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
        var serverLineTotal = R(R(net) + R(R(net) * rate));

        Assert.Equal(serverLineTotal, StorefrontPricing.FinalPrice(net, rate, true));
    }
}
