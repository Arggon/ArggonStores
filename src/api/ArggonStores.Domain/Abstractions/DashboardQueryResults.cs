namespace ArggonStores.Domain.Abstractions;









public record DashboardTurnoverPeriodsUtc
{
    public DateTime NowUtc { get; init; }
    public DateTime CurrentFromUtc { get; init; }
    public DateTime PreviousFromUtc { get; init; }
}


public record DashboardStatsQueryResult
{
    public int TotalSkuCount { get; init; }
    public decimal InventoryValue { get; init; }
    public int LowStockCount { get; init; }
    public int OutOfStockCount { get; init; }
    public double UnitsSoldCurrentPeriod { get; init; }
    public double UnitsSoldPreviousPeriod { get; init; }
    public decimal TotalStock { get; init; }
    public List<CategoryStockQueryItem> StockByCategory { get; init; } = [];
}


public record CategoryStockQueryItem
{
    public string CategoryName { get; init; } = string.Empty;
    public decimal TotalStock { get; init; }
}


public record CriticalStockQueryItem
{
    public Guid ProductId { get; init; }
    public string ProductName { get; init; } = string.Empty;
    public string? Barcode { get; init; }
    public decimal CurrentStock { get; init; }
    public int MinStock { get; init; }
    public string CategoryName { get; init; } = string.Empty;
}


public record RecentMovementQueryItem
{
    public Guid Id { get; init; }
    public string ProductName { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public decimal Quantity { get; init; }
    public DateTime CreatedAt { get; init; }
    public string UserName { get; init; } = string.Empty;
}
