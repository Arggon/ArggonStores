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
    public int Quantity { get; set; }
    public decimal? Weight { get; set; }
    public decimal LineTotal { get; set; }
    public decimal Stock { get; set; }
}
