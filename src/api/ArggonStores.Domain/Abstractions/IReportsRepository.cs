using ArggonStores.Domain.Enums;

namespace ArggonStores.Domain.Abstractions;

public sealed record ReportSaleRow(DateTime CreatedAtUtc, decimal Total, PaymentMethod PaymentMethod);
public sealed record ReportProductRow(Guid ProductId, string ProductName, decimal Quantity, decimal Revenue);
public sealed record ReportShiftRow(Guid Id, string CashierName, DateTime OpenedAtUtc, DateTime? ClosedAtUtc, bool IsOpen, decimal OpeningBalance, decimal ExpectedBalance, decimal? ClosingBalance, decimal? Difference);
public sealed record ReportStockRow(Guid ProductId, string ProductName, decimal Stock, int MinStock);

/// <summary>Read-only queries behind the Reportes page. All queries are scoped to one store.</summary>
public interface IReportsRepository
{
    Task<List<ReportSaleRow>> GetCompletedSalesAsync(Guid storeId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
    Task<List<ReportProductRow>> GetTopProductsAsync(Guid storeId, DateTime fromUtc, DateTime toUtc, int take, CancellationToken ct = default);
    Task<List<ReportShiftRow>> GetShiftsAsync(Guid storeId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
    Task<List<ReportStockRow>> GetLowStockAsync(Guid storeId, int take, CancellationToken ct = default);
    Task<(int ActiveProducts, int OutOfStock, int LowStock)> GetStockCountsAsync(Guid storeId, CancellationToken ct = default);
}
