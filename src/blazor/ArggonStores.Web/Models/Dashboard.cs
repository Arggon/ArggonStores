namespace ArggonStores.Web.Models;

public class DashboardStats
{
    public int TotalSkuCount { get; set; }
    public decimal InventoryValue { get; set; }
    public int LowStockCount { get; set; }
    public int OutOfStockCount { get; set; }
    public List<CriticalStockAlert> CriticalStockAlerts { get; set; } = new();
    public List<RecentMovement> RecentMovements { get; set; } = new();
    public List<CategoryStock> StockByCategory { get; set; } = new();
    public decimal TurnoverRate { get; set; }
    public decimal TurnoverRateChange { get; set; }
}

public class CriticalStockAlert
{
    public string ProductId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public decimal CurrentStock { get; set; }
    public decimal MinStock { get; set; }
    public string CategoryName { get; set; } = string.Empty;
}

public class RecentMovement
{
    public string Id { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
}

public class CategoryStock
{
    public string CategoryName { get; set; } = string.Empty;
    public decimal TotalStock { get; set; }
    public decimal Percentage { get; set; }
}
