namespace ArggonStores.Shared.CashShift;

public class StartShiftRequest
{
    public decimal OpeningBalance { get; set; }
    public string? Notes { get; set; }
}

public class EndShiftRequest
{
    public decimal ClosingBalance { get; set; }
    public string? Notes { get; set; }
}

public class PayInRequest
{
    public decimal Amount { get; set; }
    public string? Notes { get; set; }
}

public class PayOutRequest
{
    public decimal Amount { get; set; }
    public string? Notes { get; set; }
}

public class AdjustShiftRequest
{
    public decimal NewClosingBalance { get; set; }
    public string? Note { get; set; }
}

public class CashShiftResponse
{
    public Guid Id { get; set; }
    public Guid StoreId { get; set; }
    public Guid CashierId { get; set; }
    public string CashierName { get; set; } = string.Empty;
    public DateTime OpenedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public decimal OpeningBalance { get; set; }
    public decimal? ClosingBalance { get; set; }
    public decimal ExpectedBalance { get; set; }
    public decimal? Difference { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public int TransactionCount { get; set; }
    public decimal TotalSales { get; set; }
    public decimal TotalCardPayments { get; set; }
    public decimal TotalCashPayments { get; set; }
    public decimal TotalPayIns { get; set; }
    public decimal TotalPayOuts { get; set; }
    public decimal TotalVoids { get; set; }
    public string ReconciliationStatus { get; set; } = string.Empty;
    public Guid? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? AdjustedByUserId { get; set; }
    public DateTime? AdjustedAt { get; set; }
    public string? AdjustmentNote { get; set; }
}

public class CashShiftSummary
{
    public Guid Id { get; set; }
    public string CashierName { get; set; } = string.Empty;
    public DateTime OpenedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public decimal OpeningBalance { get; set; }
    public decimal? ClosingBalance { get; set; }
    public decimal ExpectedBalance { get; set; }
    public decimal? Difference { get; set; }
    public string Status { get; set; } = string.Empty;
    public string ReconciliationStatus { get; set; } = string.Empty;
    public Guid? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? AdjustedByUserId { get; set; }
    public DateTime? AdjustedAt { get; set; }
    public string? AdjustmentNote { get; set; }
}

public class CashTransactionResponse
{
    public Guid Id { get; set; }
    public Guid CashShiftId { get; set; }
    public string Type { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string? ReferenceType { get; set; }
    public Guid? ReferenceId { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? Notes { get; set; }
}

public class CashShiftReport
{
    public CashShiftResponse Shift { get; set; } = new();
    public CashShiftReportSummary Summary { get; set; } = new();
    public List<CashTransactionResponse> Transactions { get; set; } = [];
}

public class CashShiftReportSummary
{
    public decimal TotalSales { get; set; }
    public decimal TotalCardPayments { get; set; }
    public decimal TotalCashPayments { get; set; }
    public decimal TotalPayIns { get; set; }
    public decimal TotalPayOuts { get; set; }
    public decimal TotalVoids { get; set; }
    public int TransactionCount { get; set; }
    public decimal AverageSale { get; set; }
}
