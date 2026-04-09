namespace ArggonStores.Application.DTOs;

public class SalesStatsResponse
{
    public decimal TotalRevenue { get; set; }
    public int TransactionCount { get; set; }
    public decimal AverageSale { get; set; }
    public decimal? RevenueChangePercent { get; set; }
    public decimal? TransactionChangePercent { get; set; }
    public decimal? AvgSaleChangePercent { get; set; }
    public int LowStockCount { get; set; }
}
