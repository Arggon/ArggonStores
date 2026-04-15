namespace ArggonStores.Application.DTOs;

public class CreateOrUpdateCartRequest
{
    public Guid? CartId { get; set; }
    public string? CustomerEmail { get; set; }
    public List<CartLineRequest> Items { get; set; } = [];
}

public class CartLineRequest
{
    public Guid ProductId { get; set; }
    public decimal Quantity { get; set; }
}

public class EcommerceCartDto
{
    public Guid Id { get; set; }
    public string? CustomerEmail { get; set; }
    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<EcommerceCartItemDto> Items { get; set; } = [];
}

public class EcommerceCartItemDto
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal TaxRate { get; set; }
    public decimal LineSubTotal { get; set; }
    public decimal LineTaxTotal { get; set; }
    public decimal LineTotal { get; set; }
}
