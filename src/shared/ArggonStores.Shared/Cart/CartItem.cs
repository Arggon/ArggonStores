namespace ArggonStores.Shared.Cart;

public class CartItem
{
    public const string UnitTypeUnit = "Unit";
    public const string UnitTypeWeight = "Weight";






    public const int MaxWeightDecimalPlaces = 2;





    public const decimal MinWeightQuantity = 0.01m;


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








    public static decimal QuantityGridFor(string? unitType) =>
        unitType == UnitTypeWeight ? MinWeightQuantity : UnitQuantityStep;







    public static bool IsWithinDecimalPlaces(decimal quantity, string? unitType) =>
        quantity == SnapToGrid(quantity, unitType);






    public static decimal SnapToGrid(decimal quantity, string? unitType)
    {
        var grid = QuantityGridFor(unitType);
        return Math.Round(quantity / grid, MidpointRounding.AwayFromZero) * grid;
    }
}
