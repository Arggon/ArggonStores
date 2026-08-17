using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Entities;

public class CashShift
{
    public Guid Id { get; set; }
    public Guid StoreId { get; set; }
    public Store? Store { get; set; }
    public Guid CashierId { get; set; }
    public User? Cashier { get; set; }
    public DateTime OpenedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public decimal OpeningBalance { get; set; }
    public decimal? ClosingBalance { get; set; }
    public decimal ExpectedBalance { get; set; }
    public decimal? Difference { get; set; }
    public CashShiftStatus Status { get; set; }
    public string? Notes { get; set; }
    public ICollection<CashTransaction> Transactions { get; set; } = [];
}
