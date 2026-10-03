namespace ArggonStores.Domain.Abstractions;

/// <summary>
/// The UTC instants bounding the dashboard turnover windows (current and
/// previous), computed by the caller: both window starts are anchored at a
/// store-local midnight when the store has a configured timezone, otherwise
/// at the exact rolling UTC instants (now − 30d / − 60d). The current window
/// is [CurrentFromUtc, NowUtc); the previous one [PreviousFromUtc,
/// CurrentFromUtc) — contiguous, no sale counted twice or dropped.
/// </summary>
public record DashboardTurnoverPeriodsUtc
{
    public DateTime NowUtc { get; init; }
    public DateTime CurrentFromUtc { get; init; }
    public DateTime PreviousFromUtc { get; init; }
}

/// <summary>Aggregated dashboard statistics computed in the database.</summary>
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

/// <summary>Aggregated stock for a single category (GROUP BY).</summary>
public record CategoryStockQueryItem
{
    public string CategoryName { get; init; } = string.Empty;
    public decimal TotalStock { get; init; }
}

/// <summary>A critically low-stock product with its category name resolved.</summary>
public record CriticalStockQueryItem
{
    public Guid ProductId { get; init; }
    public string ProductName { get; init; } = string.Empty;
    public string? Barcode { get; init; }
    public decimal CurrentStock { get; init; }
    public int MinStock { get; init; }
    public string CategoryName { get; init; } = string.Empty;
}

/// <summary>A recent stock movement with product and user names resolved.</summary>
public record RecentMovementQueryItem
{
    public Guid Id { get; init; }
    public string ProductName { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public decimal Quantity { get; init; }
    public DateTime CreatedAt { get; init; }
    public string UserName { get; init; } = string.Empty;
}
