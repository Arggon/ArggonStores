namespace ArggonStores.Shared.Sales;

/// <summary>Dashboard overview statistics for inventory management.</summary>
public record DashboardStatsResponse
{
    /// <summary>Total number of unique SKUs in inventory.</summary>
    public int TotalSkuCount { get; init; }
    /// <summary>Total estimated value of current inventory.</summary>
    public decimal InventoryValue { get; init; }
    /// <summary>Number of products with stock below minimum levels.</summary>
    public int LowStockCount { get; init; }
    /// <summary>Number of products currently out of stock.</summary>
    public int OutOfStockCount { get; init; }
    /// <summary>List of products requiring immediate restock attention.</summary>
    public List<CriticalStockAlertDto> CriticalStockAlerts { get; init; } = [];
    /// <summary>Recent inventory movements (entries and exits).</summary>
    public List<RecentMovementDto> RecentMovements { get; init; } = [];
    /// <summary>Stock distribution grouped by category.</summary>
    public List<CategoryStockDto> StockByCategory { get; init; } = [];
    /// <summary>Current inventory turnover rate.</summary>
    public decimal TurnoverRate { get; init; }
    /// <summary>Change in turnover rate compared to the previous period.</summary>
    public decimal TurnoverRateChange { get; init; }
}

/// <summary>Alert for a product with critically low stock.</summary>
public record CriticalStockAlertDto
{
    /// <summary>Identifier of the product.</summary>
    public Guid ProductId { get; init; }
    /// <summary>Product display name.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Product barcode.</summary>
    public string Barcode { get; init; } = string.Empty;
    /// <summary>Current stock level.</summary>
    public int CurrentStock { get; init; }
    /// <summary>Minimum stock threshold.</summary>
    public int MinStock { get; init; }
    /// <summary>Name of the product category.</summary>
    public string CategoryName { get; init; } = string.Empty;
}

/// <summary>Record of a recent stock movement (entry or exit).</summary>
public record RecentMovementDto
{
    /// <summary>Unique identifier of the movement record.</summary>
    public Guid Id { get; init; }
    /// <summary>Name of the product that was moved.</summary>
    public string ProductName { get; init; } = string.Empty;
    /// <summary>Type of movement (e.g. Inbound, Outbound, Adjustment).</summary>
    public string Type { get; init; } = string.Empty;
    /// <summary>Quantity of product moved.</summary>
    public decimal Quantity { get; init; }
    /// <summary>Date and time the movement occurred.</summary>
    public DateTimeOffset CreatedAt { get; init; }
    /// <summary>Name of the user who performed the movement.</summary>
    public string UserName { get; init; } = string.Empty;
}

/// <summary>Stock distribution for a single category.</summary>
public record CategoryStockDto
{
    /// <summary>Display name of the category.</summary>
    public string CategoryName { get; init; } = string.Empty;
    /// <summary>Total stock quantity in this category.</summary>
    public int TotalStock { get; init; }
    /// <summary>Percentage of total inventory represented by this category.</summary>
    public decimal Percentage { get; init; }
}
