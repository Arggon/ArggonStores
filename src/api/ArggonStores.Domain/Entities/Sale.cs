using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Entities;

public class Sale
{
    public Guid Id { get; set; }
    public Guid? StoreId { get; set; }
    public Guid ExternalId { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public Guid? CashierId { get; set; }
    public string? CashierName { get; set; }
    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public decimal CashTendered { get; set; }
    public decimal ChangeGiven { get; set; }
    public SaleStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? Source { get; set; }
    public string? PaymentMethod { get; set; }
    public ICollection<SaleItem> Items { get; set; } = new List<SaleItem>();
    public User? Cashier { get; set; }
}
