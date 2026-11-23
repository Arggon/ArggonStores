using ArggonStores.Web.Helpers;

namespace ArggonStores.Web.Tests.Helpers;



public class StorefrontPricingTest
{
    [Theory]
    [InlineData(4850, 0.21, true, 5868.50)]
    [InlineData(4850, 0.21, false, 4850)]
    [InlineData(4.9, 0.21, true, 5.93)]
    [InlineData(100, 0.105, true, 110.50)]
    [InlineData(100, 0, true, 100)]
    [InlineData(0.05, 0.21, true, 0.06)]
    public void FinalPrice_AppliesIvaOnlyWhenTaxesEnabled(decimal net, decimal rate, bool enabled, decimal expected)
    {
        Assert.Equal(expected, StorefrontPricing.FinalPrice(net, rate, enabled));
    }

    [Theory]
    [InlineData(4850, 0.21)]
    [InlineData(1290, 0.21)]
    [InlineData(399.99, 0.105)]
    public void FinalPrice_ForOneUnit_MatchesServerChargedLineTotal(decimal net, decimal rate)
    {

        static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
        var serverLineTotal = R(R(net) + R(R(net) * rate));

        Assert.Equal(serverLineTotal, StorefrontPricing.FinalPrice(net, rate, true));
    }
}
