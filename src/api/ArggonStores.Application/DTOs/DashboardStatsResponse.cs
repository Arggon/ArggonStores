namespace ArggonStores.Application.DTOs;

public record DashboardStatsResponse(
    int TotalSkuCount,
    decimal InventoryValue,
    int LowStockCount,
    int OutOfStockCount,
    List<CriticalStockAlertDto> CriticalStockAlerts,
    List<RecentMovementDto> RecentMovements,
    List<CategoryStockDto> StockByCategory,
    decimal TurnoverRate,
    decimal TurnoverRateChange
);

public record CriticalStockAlertDto(
    Guid ProductId,
    string Name,
    string Barcode,
    int CurrentStock,
    int MinStock,
    string CategoryName
);

public record RecentMovementDto(
    Guid Id,
    string ProductName,
    string Type,
    decimal Quantity,
    DateTime CreatedAt,
    string UserName
);

public record CategoryStockDto(
    string CategoryName,
    int TotalStock,
    decimal Percentage
);
