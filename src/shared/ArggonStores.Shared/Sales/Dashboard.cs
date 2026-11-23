namespace ArggonStores.Shared.Sales;


public record DashboardStatsResponse
{

    public int TotalSkuCount { get; init; }

    public decimal InventoryValue { get; init; }

    public int LowStockCount { get; init; }

    public int OutOfStockCount { get; init; }

    public List<CriticalStockAlertDto> CriticalStockAlerts { get; init; } = [];

    public List<RecentMovementDto> RecentMovements { get; init; } = [];

    public List<CategoryStockDto> StockByCategory { get; init; } = [];

    public decimal TurnoverRate { get; init; }

    public decimal TurnoverRateChange { get; init; }
}


public record CriticalStockAlertDto
{

    public Guid ProductId { get; init; }

    public string Name { get; init; } = string.Empty;

    public string Barcode { get; init; } = string.Empty;

    public int CurrentStock { get; init; }

    public int MinStock { get; init; }

    public string CategoryName { get; init; } = string.Empty;
}


public record RecentMovementDto
{

    public Guid Id { get; init; }

    public string ProductName { get; init; } = string.Empty;

    public string Type { get; init; } = string.Empty;

    public decimal Quantity { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public string UserName { get; init; } = string.Empty;
}


public record CategoryStockDto
{

    public string CategoryName { get; init; } = string.Empty;

    public int TotalStock { get; init; }

    public decimal Percentage { get; init; }
}
