namespace ArggonStores.Web.Models;

public class StorefrontProduct
{
    public string Id { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public decimal? BasePrice { get; set; }
    public decimal TaxRate { get; set; }
    public string UnitType { get; set; } = "Unit";
    public string? CategoryName { get; set; }
    public decimal AvailableStock { get; set; }
    public bool InStock { get; set; }
}

public class StorefrontCartItem
{
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal TaxRate { get; set; }
    public decimal LineSubTotal { get; set; }
    public decimal LineTaxTotal { get; set; }
    public decimal LineTotal { get; set; }
}

public class StorefrontCart
{
    public string Id { get; set; } = string.Empty;
    public string? CustomerEmail { get; set; }
    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
    public List<StorefrontCartItem> Items { get; set; } = new();
}

public class CreateOrUpdateCartRequest
{
    public string? CartId { get; set; }
    public string? CustomerEmail { get; set; }
    public List<CartRequestItem> Items { get; set; } = new();
}

public class CartRequestItem
{
    public string ProductId { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
}

public class CreateStoreOrderRequest
{
    public string CartId { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public string? CustomerPhone { get; set; }
    public string FulfillmentMethod { get; set; } = "Pickup";
    public string? ShippingAddressLine1 { get; set; }
    public string? ShippingAddressLine2 { get; set; }
    public string? City { get; set; }
    public string? StateOrProvince { get; set; }
    public string? PostalCode { get; set; }
    public string? Notes { get; set; }
}

public class StorefrontOrderItem
{
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal TaxRate { get; set; }
    public decimal LineSubTotal { get; set; }
    public decimal LineTaxTotal { get; set; }
    public decimal LineTotal { get; set; }
}

public class StorefrontOrder
{
    public string Id { get; set; } = string.Empty;
    public string? OrderToken { get; set; }
    public string SourceCartId { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public string? CustomerPhone { get; set; }
    public string FulfillmentMethod { get; set; } = "Pickup";
    public string? ShippingAddressLine1 { get; set; }
    public string? ShippingAddressLine2 { get; set; }
    public string? City { get; set; }
    public string? StateOrProvince { get; set; }
    public string? PostalCode { get; set; }
    public string? Notes { get; set; }
    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public string Status { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
    public string? PaidAt { get; set; }
    public string? ProcessedBy { get; set; }
    public List<StorefrontOrderItem> Items { get; set; } = new();
}

public class StoreCartLine
{
    public StorefrontProduct Product { get; set; } = new();
    public decimal Quantity { get; set; }
}
