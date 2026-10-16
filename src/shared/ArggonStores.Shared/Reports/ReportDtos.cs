namespace ArggonStores.Shared.Reports;

public sealed class StoreReportResponse
{
    /// <summary>Inclusive range in the store's local calendar.</summary>
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public string TimeZone { get; set; } = string.Empty;

    public decimal TotalSales { get; set; }
    public int SaleCount { get; set; }
    public decimal AverageTicket { get; set; }
    public decimal CashSales { get; set; }
    public decimal CardSales { get; set; }

    public List<SalesByDayRow> SalesByDay { get; set; } = [];
    public List<SalesByProductRow> TopProducts { get; set; } = [];
    public CashShiftsReport CashShifts { get; set; } = new();
    public StockReport Stock { get; set; } = new();
}

public sealed class SalesByDayRow
{
    public DateOnly Date { get; set; }
    public int SaleCount { get; set; }
    public decimal Total { get; set; }
}

public sealed class SalesByProductRow
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal Revenue { get; set; }
}

public sealed class CashShiftsReport
{
    public int ShiftCount { get; set; }
    public int OpenCount { get; set; }
    public decimal TotalDifference { get; set; }
    public List<CashShiftReportRow> Shifts { get; set; } = [];
}

public sealed class CashShiftReportRow
{
    public Guid Id { get; set; }
    public string CashierName { get; set; } = string.Empty;
    public DateTime OpenedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public bool IsOpen { get; set; }
    public decimal OpeningBalance { get; set; }
    public decimal ExpectedBalance { get; set; }
    public decimal? ClosingBalance { get; set; }
    public decimal? Difference { get; set; }
}

public sealed class StockReport
{
    public int ActiveProducts { get; set; }
    public int OutOfStock { get; set; }
    public int LowStock { get; set; }
    public List<StockReportRow> LowStockItems { get; set; } = [];
}

public sealed class StockReportRow
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public decimal Stock { get; set; }
    public int MinStock { get; set; }
}
