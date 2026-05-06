namespace ArggonStores.Web.Models;

public record CartItem
{
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string? Barcode { get; set; }
    public string UnitType { get; set; } = "Unit";
    public decimal UnitPrice { get; set; }
    public decimal TaxRate { get; set; }
    public int Quantity { get; set; }
    public decimal? Weight { get; set; }
    public decimal LineTotal { get; set; }
}
