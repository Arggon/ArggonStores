namespace ArggonStores.Application.DTOs;

public class CreateSaleRequest
{
    public Guid ExternalId { get; set; }
    public List<SaleItemRequest> Items { get; set; } = [];
    public decimal CashTendered { get; set; }
    public string? PaymentMethod { get; set; }
}

public class SaleItemRequest
{
    public Guid ProductId { get; set; }
    public decimal Quantity { get; set; }
}
