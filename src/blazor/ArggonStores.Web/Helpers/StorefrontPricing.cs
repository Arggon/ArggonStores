namespace ArggonStores.Web.Helpers;

/// <summary>
/// Consumer-facing price display for the storefront (bug-storefront-prices-exclude-iva).
/// Product prices are stored NET of IVA and both the POS (Sale.CalculateTotals) and the
/// storefront cart/order (CartService) charge net + IVA, so every price a consumer sees
/// must be the final price including IVA (Ley 24.240 art. 7 / Res. 7/2002: final price
/// shown to consumers). With the tax kill-switch off no IVA is charged, so the net price
/// is already final. Rounding mirrors Money.Round (2 decimals, away from zero).
/// </summary>
public static class StorefrontPricing
{
    public static decimal FinalPrice(decimal netPrice, decimal taxRate, bool taxesEnabled) =>
        taxesEnabled
            ? Math.Round(netPrice * (1m + taxRate), 2, MidpointRounding.AwayFromZero)
            : netPrice;
}
