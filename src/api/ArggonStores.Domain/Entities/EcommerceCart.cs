namespace ArggonStores.Domain.Entities;

public class EcommerceCart
{
    public Guid Id { get; set; }
    public Guid? StoreId { get; set; }
    public string? CustomerEmail { get; set; }
    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public ICollection<EcommerceCartItem> Items { get; set; } = [];
}

public class EcommerceCartItem
{
    public Guid Id { get; set; }
    public Guid EcommerceCartId { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal TaxRate { get; set; }
    public decimal LineSubTotal { get; set; }
    public decimal LineTaxTotal { get; set; }
    public decimal LineTotal { get; set; }

    public EcommerceCart Cart { get; set; } = null!;
}
