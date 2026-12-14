using ArggonStores.Shared.Formatting;

namespace ArggonStores.Web.Helpers;

public static class StorefrontPricing
{
    public static decimal FinalPrice(decimal netPrice, decimal taxRate, bool taxesEnabled) =>
        taxesEnabled
            ? MoneyMath.Round(netPrice * (1m + taxRate))
            : netPrice;
}
