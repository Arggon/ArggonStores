namespace ArggonStores.Web.Helpers;









public static class StorefrontPricing
{
    public static decimal FinalPrice(decimal netPrice, decimal taxRate, bool taxesEnabled) =>
        taxesEnabled
            ? Math.Round(netPrice * (1m + taxRate), 2, MidpointRounding.AwayFromZero)
            : netPrice;
}
