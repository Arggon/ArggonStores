namespace ArggonStores.Shared.Cart;

public class CartItem
{
    public const string UnitTypeUnit = "Unit";
    public const string UnitTypeWeight = "Weight";

    /// <summary>Canonical quantity step for weight products (kg), shared by client entry and server validation.</summary>
    public const decimal WeightQuantityStep = 0.1m;

    /// <summary>Canonical quantity step for unit products, shared by client entry and server validation.</summary>
    public const decimal UnitQuantityStep = 1m;

    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string? Barcode { get; set; }
    public string UnitType { get; set; } = UnitTypeUnit;
    public decimal UnitPrice { get; set; }
    public decimal TaxRate { get; set; }
    public decimal Quantity { get; set; }
    public decimal? Weight { get; set; }
    public decimal LineTotal { get; set; }
    public decimal Stock { get; set; }

    /// <summary>
    /// Quantity step for a given unit type: weight-based products step in <see cref="WeightQuantityStep"/>
    /// (0.1 kg) increments, unit-based products in whole units (<see cref="UnitQuantityStep"/>).
    /// This is the single source of truth: client steppers step entry by it and server-side
    /// validation (CartService/SaleService) rejects weight quantities that are not exact
    /// multiples of it.
    /// </summary>
    public static decimal QuantityStepFor(string? unitType) =>
        unitType == UnitTypeWeight ? WeightQuantityStep : UnitQuantityStep;

    /// <summary>
    /// True when <paramref name="quantity"/> is an exact multiple of the canonical step for
    /// <paramref name="unitType"/>. Uses exact decimal arithmetic (no tolerance margin).
    /// </summary>
    public static bool IsOnStep(decimal quantity, string? unitType) =>
        quantity % QuantityStepFor(unitType) == 0m;

    /// <summary>
    /// Snaps <paramref name="quantity"/> to the nearest multiple of the canonical step for
    /// <paramref name="unitType"/> (midpoints round away from zero), so a typed value like
    /// 1.75 kg commits as 1.8 kg instead of a quantity the server would reject.
    /// </summary>
    public static decimal SnapToStep(decimal quantity, string? unitType)
    {
        var step = QuantityStepFor(unitType);
        return Math.Round(quantity / step, MidpointRounding.AwayFromZero) * step;
    }
}
