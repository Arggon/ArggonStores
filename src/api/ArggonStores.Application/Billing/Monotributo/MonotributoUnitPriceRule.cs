namespace ArggonStores.Application.Billing.Monotributo;

/// <summary>
/// Finance #974: precio unitario máximo applies to venta de cosas muebles only.
/// SaaS / Factura C servicios → N/A. Do not block B4 issuance. Disabled hook kept for a future goods SKU path.
/// </summary>
public enum MonotributoActivityKind
{
    Services = 0,
    Goods = 1,
}

public enum MonotributoUnitPriceCheckOutcome
{
    NotApplicableForServices = 0,
    Disabled = 1,
    WithinLimit = 2,
    ExceedsLimit = 3,
}

public readonly record struct MonotributoUnitPriceCheckResult(
    MonotributoUnitPriceCheckOutcome Outcome,
    decimal? UnitPriceArs,
    decimal? MaxUnitPriceArs);

public static class MonotributoUnitPriceRule
{
    /// <summary>
    /// Default ARCA goods max (valores desde 1/08/2026). Configurable via Billing options — never the sole source of truth.
    /// </summary>
    public const decimal DefaultGoodsMaxUnitPriceArs = 716_840.77m;

    public static MonotributoUnitPriceCheckResult Evaluate(
        MonotributoActivityKind activity,
        decimal unitPriceArs,
        decimal maxUnitPriceArs,
        bool checkEnabled)
    {
        if (activity == MonotributoActivityKind.Services)
        {
            return new MonotributoUnitPriceCheckResult(
                MonotributoUnitPriceCheckOutcome.NotApplicableForServices,
                unitPriceArs,
                maxUnitPriceArs);
        }

        if (!checkEnabled)
        {
            return new MonotributoUnitPriceCheckResult(
                MonotributoUnitPriceCheckOutcome.Disabled,
                unitPriceArs,
                maxUnitPriceArs);
        }

        var price = decimal.Round(unitPriceArs, 2, MidpointRounding.AwayFromZero);
        var max = decimal.Round(maxUnitPriceArs, 2, MidpointRounding.AwayFromZero);
        if (price > max)
        {
            return new MonotributoUnitPriceCheckResult(
                MonotributoUnitPriceCheckOutcome.ExceedsLimit,
                price,
                max);
        }

        return new MonotributoUnitPriceCheckResult(
            MonotributoUnitPriceCheckOutcome.WithinLimit,
            price,
            max);
    }
}
