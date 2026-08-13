using ArggonStores.Domain;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

public class SaleItem
{
    public SaleItem()
    {
    }

    internal SaleItem(string productName, decimal unitPrice, decimal quantity, decimal taxRate)
    {
        if (quantity <= 0)
        {
            throw new DomainValidationException("Quantity must be greater than zero.");
        }

        ProductName = productName;
        UnitPrice = unitPrice;
        Quantity = quantity;
        TaxRate = taxRate;
    }

    public SaleItem(
        Guid id,
        Guid saleId,
        Guid productId,
        string productName,
        string barcode,
        decimal unitPrice,
        decimal quantity,
        decimal taxRate,
        decimal? weight = null,
        decimal? lineTotal = null)
    {
        if (quantity <= 0)
        {
            throw new DomainValidationException("Quantity must be greater than zero.");
        }

        Id = id;
        SaleId = saleId;
        ProductId = productId;
        ProductName = productName;
        Barcode = barcode;
        UnitPrice = unitPrice;
        Quantity = quantity;
        TaxRate = taxRate;
        Weight = weight;
        if (lineTotal.HasValue)
        {
            LineTotal = lineTotal.Value;
        }
        else
        {
            CalculateLineTotal();
        }
    }

    public SaleItem(
        Guid id,
        Guid productId,
        string productName,
        string barcode,
        decimal unitPrice,
        decimal quantity,
        decimal taxRate,
        decimal? weight = null,
        decimal? lineTotal = null)
        : this(id, default, productId, productName, barcode, unitPrice, quantity, taxRate, weight, lineTotal)
    {
    }

    public Guid Id { get; private set; }
    public Guid SaleId { get; private set; }
    public Guid ProductId { get; private set; }
    public string ProductName { get; private set; } = string.Empty;
    public string Barcode { get; private set; } = string.Empty;
    public decimal UnitPrice { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal TaxRate { get; private set; }
    public decimal LineTotal { get; private set; }
    public decimal? Weight { get; private set; }
    public Sale Sale { get; set; } = null!;

    public void CalculateLineTotal()
    {
        LineTotal = Money.Round(UnitPrice * Quantity);
    }
}
