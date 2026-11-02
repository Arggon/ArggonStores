using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Entities;

public class CashShift : ITenantScoped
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
    public CashReconciliationStatus ReconciliationStatus { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? AdjustedByUserId { get; set; }
    public DateTime? AdjustedAt { get; set; }
    public string? AdjustmentNote { get; set; }
    public string? Notes { get; set; }
    public ICollection<CashTransaction> Transactions { get; set; } = [];
}
