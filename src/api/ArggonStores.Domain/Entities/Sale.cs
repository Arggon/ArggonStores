using ArggonStores.Domain;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

public class Sale
{
    public Sale()
    {
    }

    internal Sale(SaleStatus status)
    {
        Status = status;
    }

    public Sale(
        Guid id,
        Guid externalId,
        Guid? storeId,
        string receiptNumber,
        Guid? cashierId,
        string? cashierName,
        decimal subTotal,
        decimal taxTotal,
        decimal total,
        decimal cashTendered,
        decimal changeGiven,
        SaleStatus status,
        DateTime createdAt,
        string? source = null,
        PaymentMethod? paymentMethod = null)
    {
        Id = id;
        ExternalId = externalId;
        StoreId = storeId;
        ReceiptNumber = receiptNumber;
        CashierId = cashierId;
        CashierName = cashierName;
        SubTotal = subTotal;
        TaxTotal = taxTotal;
        Total = total;
        CashTendered = cashTendered;
        ChangeGiven = changeGiven;
        Status = status;
        CreatedAt = createdAt;
        Source = source;
        PaymentMethod = paymentMethod ?? PaymentMethod.Cash;
    }

    /// <summary>Unique filtered index on <see cref="OrderId"/>: one sale per e-commerce order.</summary>
    public const string OrderIdUniqueIndexName = "IX_Sales_OrderId";

    /// <summary>Unique index on <see cref="ExternalId"/> (order sales use the order id).</summary>
    public const string ExternalIdUniqueIndexName = "IX_Sales_ExternalId";

    public Guid Id { get; private set; }
    public Guid? StoreId { get; private set; }

    /// <summary>
    /// The e-commerce order this sale was converted from, or null for POS sales.
    /// Unique, so a paid order can never produce two sales (Security P2-1, #746).
    /// </summary>
    public Guid? OrderId { get; private set; }
    public Guid ExternalId { get; private set; }
    public string ReceiptNumber { get; private set; } = string.Empty;
    public Guid? CashierId { get; private set; }
    public string? CashierName { get; private set; }
    public decimal SubTotal { get; private set; }
    public decimal TaxTotal { get; private set; }
    public decimal Total { get; private set; }
    public decimal CashTendered { get; private set; }
    public decimal ChangeGiven { get; private set; }
    public SaleStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public string? Source { get; private set; }
    public PaymentMethod PaymentMethod { get; private set; }
    /// <summary>
    /// Customer from the store's Clientes list, or null for "Consumidor Final"
    /// (anonymous counter sale). Name/document are snapshotted at sale time so the
    /// receipt and history stay stable if the customer is later edited or deleted.
    /// </summary>
    public Guid? CustomerId { get; private set; }
    public string? CustomerName { get; private set; }
    public string? CustomerDocument { get; private set; }
    public ICollection<SaleItem> Items { get; set; } = new List<SaleItem>();
    public User? Cashier { get; set; }

    public void LinkToOrder(Guid orderId)
    {
        OrderId = orderId;
    }

    public void CalculateTotals()
    {
        var subtotal = 0m;
        foreach (var item in Items)
        {
            item.CalculateLineTotal();
            subtotal += item.LineTotal;
        }

        SubTotal = Money.Round(subtotal);

        var taxTotal = 0m;
        foreach (var item in Items)
        {
            taxTotal += item.LineTotal * item.TaxRate;
        }

        TaxTotal = Money.Round(taxTotal);
        Total = Money.Round(SubTotal + TaxTotal);
    }

    public void Complete(PaymentMethod paymentMethod, decimal cashTendered)
    {
        var isCash = paymentMethod == PaymentMethod.Cash;

        if (isCash && cashTendered < Total)
        {
            throw new DomainValidationException("Cash tendered is insufficient.");
        }

        PaymentMethod = paymentMethod;
        CashTendered = Money.Round(cashTendered);
        ChangeGiven = isCash ? Money.Round(cashTendered - Total) : 0;
        Status = SaleStatus.Completed;
    }

    public void AssignCustomer(StoreCustomer customer)
    {
        ArgumentNullException.ThrowIfNull(customer);
        if (StoreId is null || customer.StoreId != StoreId)
            throw new ArggonStores.Domain.Exceptions.DomainValidationException("El cliente no pertenece a esta tienda.");
        CustomerId = customer.Id;
        CustomerName = customer.FullName;
        CustomerDocument = customer.DocumentNumber;
    }

    public void Void()
    {
        if (Status != SaleStatus.Completed)
        {
            throw new DomainValidationException("Only completed sales can be voided.");
        }

        Status = SaleStatus.Voided;
    }
}
