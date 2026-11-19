using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

public class EcommerceCart : ITenantScoped
{
    public EcommerceCart()
    {
    }

    public EcommerceCart(
        Guid id,
        Guid storeId,
        DateTime createdAt,
        string? customerEmail = null,
        decimal subTotal = 0m,
        decimal taxTotal = 0m,
        decimal total = 0m,
        DateTime? updatedAt = null)
    {
        Id = id;
        StoreId = storeId;
        CreatedAt = createdAt;
        CustomerEmail = customerEmail;
        SubTotal = subTotal;
        TaxTotal = taxTotal;
        Total = total;
        UpdatedAt = updatedAt ?? createdAt;
    }

    public Guid Id { get; private set; }

    // Required: carts are only created store-scoped — the storefront resolves the
    // subdomain to an active store before any upsert (task-evaluate-non-nullable-storeid-on-ecommercecart).
    public Guid StoreId { get; private set; }
    public string? CustomerEmail { get; private set; }
    public decimal SubTotal { get; private set; }
    public decimal TaxTotal { get; private set; }
    public decimal Total { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public uint Version { get; private set; }
    public Guid? CustomerId { get; private set; }
    public Customer? Customer { get; set; }
    public ICollection<EcommerceCartItem> Items { get; set; } = [];

    public void SetTotals(decimal subTotal, decimal taxTotal, decimal total, string? customerEmail, DateTime updatedAt)
    {
        SubTotal = subTotal;
        TaxTotal = taxTotal;
        Total = total;
        CustomerEmail = customerEmail;
        UpdatedAt = updatedAt;
    }
}

public class EcommerceCartItem
{
    public EcommerceCartItem()
    {
    }

    public EcommerceCartItem(
        Guid id,
        Guid productId,
        string productName,
        string barcode,
        decimal unitPrice,
        decimal quantity,
        decimal taxRate,
        decimal lineSubTotal,
        decimal lineTaxTotal,
        decimal lineTotal)
    {
        if (quantity <= 0)
        {
            throw new DomainValidationException("Quantity must be greater than zero.");
        }

        Id = id;
        ProductId = productId;
        ProductName = productName;
        Barcode = barcode;
        UnitPrice = unitPrice;
        Quantity = quantity;
        TaxRate = taxRate;
        LineSubTotal = lineSubTotal;
        LineTaxTotal = lineTaxTotal;
        LineTotal = lineTotal;
    }

    public Guid Id { get; private set; }
    public Guid EcommerceCartId { get; private set; }
    public Guid ProductId { get; private set; }
    public string ProductName { get; private set; } = string.Empty;
    public string Barcode { get; private set; } = string.Empty;
    public decimal UnitPrice { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal TaxRate { get; private set; }
    public decimal LineSubTotal { get; private set; }
    public decimal LineTaxTotal { get; private set; }
    public decimal LineTotal { get; private set; }

    public EcommerceCart Cart { get; set; } = null!;

    public void UpdateQuantity(decimal quantity)
    {
        if (quantity <= 0)
        {
            throw new DomainValidationException("Quantity must be greater than zero.");
        }

        Quantity = quantity;
    }
}
