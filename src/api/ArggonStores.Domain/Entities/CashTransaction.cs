using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Entities;

public class CashTransaction
{
    public Guid Id { get; set; }
    public Guid CashShiftId { get; set; }
    public CashShift? CashShift { get; set; }
    public CashTransactionType Type { get; set; }
    public decimal Amount { get; set; }
    public string? ReferenceType { get; set; }
    public Guid? ReferenceId { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? Notes { get; set; }
}
