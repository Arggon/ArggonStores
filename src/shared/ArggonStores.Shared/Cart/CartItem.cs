namespace ArggonStores.Shared.Cart;

public class CartItem
{
    public const string UnitTypeUnit = "Unit";
    public const string UnitTypeWeight = "Weight";

    /// <summary>
    /// Canonical weight granularity (product decision 2026-09-17, task-align-weight-quantities-to-two-decimals):
    /// weight quantities (kg) are accepted with up to 2 decimal places — the same rule stock
    /// reception applies. Shared by client entry, cart validation and sale validation.
    /// </summary>
    public const int MaxWeightDecimalPlaces = 2;

    /// <summary>
    /// Smallest non-zero quantity on the canonical weight grid (0.01 kg): the minimum
    /// sellable weight and the unit client entry snaps onto (see <see cref="QuantityGridFor"/>).
    /// </summary>
    public const decimal MinWeightQuantity = 0.01m;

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
    /// Snap grid for a given unit type: weight quantities live on the canonical 2-decimal
    /// grid (<see cref="MinWeightQuantity"/>, i.e. up to <see cref="MaxWeightDecimalPlaces"/>
    /// decimal places), unit quantities on whole units (<see cref="UnitQuantityStep"/>).
    /// This is the single source of truth: client steppers snap typed entry onto it and
    /// server-side validation (CartService/SaleService) rejects quantities off it.
    /// </summary>
    public static decimal QuantityGridFor(string? unitType) =>
        unitType == UnitTypeWeight ? MinWeightQuantity : UnitQuantityStep;

    /// <summary>
    /// True when <paramref name="quantity"/> sits on the canonical grid for
    /// <paramref name="unitType"/>: at most <see cref="MaxWeightDecimalPlaces"/> decimal places
    /// for weight products, whole units for unit products. Exact decimal arithmetic
    /// (no tolerance margin).
    /// </summary>
    public static bool IsWithinDecimalPlaces(decimal quantity, string? unitType) =>
        quantity == SnapToGrid(quantity, unitType);

    /// <summary>
    /// Snaps <paramref name="quantity"/> onto the canonical grid for <paramref name="unitType"/>
    /// (midpoints round away from zero), so a typed value like 1.555 kg commits as 1.56 kg
    /// instead of a quantity the server would reject.
    /// </summary>
    public static decimal SnapToGrid(decimal quantity, string? unitType)
    {
        var grid = QuantityGridFor(unitType);
        return Math.Round(quantity / grid, MidpointRounding.AwayFromZero) * grid;
    }
}
