namespace ArggonStores.Shared.Cart;

public class CartItem
{
    public const string UnitTypeUnit = "Unit";
    public const string UnitTypeWeight = "Weight";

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
    /// Quantity step for a given unit type: weight-based products step in 0.5 increments,
    /// unit-based products in whole units.
    /// </summary>
    public static decimal QuantityStepFor(string? unitType) =>
        unitType == UnitTypeWeight ? 0.5m : 1m;
}
