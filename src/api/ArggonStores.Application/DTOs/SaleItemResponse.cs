namespace ArggonStores.Application.DTOs;

public class SaleItemResponse
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal? Weight { get; set; }
    public decimal TaxRate { get; set; }
    public decimal LineTotal { get; set; }
}
