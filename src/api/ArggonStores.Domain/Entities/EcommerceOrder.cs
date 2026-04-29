using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Entities;

public class EcommerceOrder
{
    public Guid Id { get; set; }
    public Guid? StoreId { get; set; }
    public Guid SourceCartId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public string? CustomerPhone { get; set; }
    public FulfillmentMethod FulfillmentMethod { get; set; }
    public string? ShippingAddressLine1 { get; set; }
    public string? ShippingAddressLine2 { get; set; }
    public string? City { get; set; }
    public string? StateOrProvince { get; set; }
    public string? PostalCode { get; set; }
    public string? Notes { get; set; }
    public string? OrderToken { get; set; }
    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public EcommerceOrderStatus Status { get; set; }
    public PaymentStatus PaymentStatus { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public string? ProcessedBy { get; set; }
    public ICollection<EcommerceOrderItem> Items { get; set; } = [];
    public ICollection<PaymentTransaction> PaymentTransactions { get; set; } = [];
}

public class EcommerceOrderItem
{
    public Guid Id { get; set; }
    public Guid EcommerceOrderId { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public decimal Quantity { get; set; }
    public decimal TaxRate { get; set; }
    public decimal LineSubTotal { get; set; }
    public decimal LineTaxTotal { get; set; }
    public decimal LineTotal { get; set; }

    public EcommerceOrder Order { get; set; } = null!;
}

public class PaymentTransaction
{
    public Guid Id { get; set; }
    public Guid EcommerceOrderId { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string? ProviderReference { get; set; }
    public string? ProviderInitPoint { get; set; }
    public decimal Amount { get; set; }
    public PaymentStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    public EcommerceOrder Order { get; set; } = null!;
}
