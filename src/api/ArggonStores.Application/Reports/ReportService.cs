using ArggonStores.Application.Sales;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Reports;

namespace ArggonStores.Application.Reports;

public sealed class ReportRangeException(string message) : Exception(message);

public interface IReportService
{
    Task<StoreReportResponse> GetAsync(Guid storeId, DateOnly? from, DateOnly? to, CancellationToken ct = default);
}

public class ReportService : IReportService
{
    public const int MaxRangeDays = 366;
    public const int DefaultRangeDays = 7;
    public const int TopProducts = 20;
    public const int LowStockRows = 50;
    /// <summary>Used when the store has no valid time zone configured (the product targets Argentina).</summary>
    public const string FallbackTimeZoneId = "America/Argentina/Buenos_Aires";

    private readonly IReportsRepository _reports;
    private readonly IStoreSettingsRepository _settings;
    private readonly TimeProvider _time;

    public ReportService(IReportsRepository reports, IStoreSettingsRepository settings, TimeProvider? time = null)
    {
        _reports = reports;
        _settings = settings;
        _time = time ?? TimeProvider.System;
    }

    public async Task<StoreReportResponse> GetAsync(Guid storeId, DateOnly? from, DateOnly? to, CancellationToken ct = default)
    {
        var settings = await _settings.GetByStoreIdAsync(storeId, ct);
        var zone = SaleService.TryResolveTimeZone(settings?.Timezone) ?? TimeZoneInfo.FindSystemTimeZoneById(FallbackTimeZoneId);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(_time.GetUtcNow().UtcDateTime, zone));
        var toDate = to ?? today;
        var fromDate = from ?? toDate.AddDays(-(DefaultRangeDays - 1));
        if (fromDate > toDate)
            throw new ReportRangeException("La fecha «desde» no puede ser posterior a «hasta».");
        if (toDate.DayNumber - fromDate.DayNumber + 1 > MaxRangeDays)
            throw new ReportRangeException($"El rango puede tener hasta {MaxRangeDays} días.");

        var fromUtc = LocalMidnightToUtc(fromDate, zone);
        var toUtc = LocalMidnightToUtc(toDate.AddDays(1), zone);

        var sales = await _reports.GetCompletedSalesAsync(storeId, fromUtc, toUtc, ct);
        var products = await _reports.GetTopProductsAsync(storeId, fromUtc, toUtc, TopProducts, ct);
        var shifts = await _reports.GetShiftsAsync(storeId, fromUtc, toUtc, ct);
        var lowStock = await _reports.GetLowStockAsync(storeId, LowStockRows, ct);
        var counts = await _reports.GetStockCountsAsync(storeId, ct);

        var byDay = sales
            .GroupBy(s => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(s.CreatedAtUtc, DateTimeKind.Utc), zone)))
            .ToDictionary(g => g.Key, g => (Count: g.Count(), Total: g.Sum(x => x.Total)));

        var days = new List<SalesByDayRow>();
        for (var d = fromDate; d <= toDate; d = d.AddDays(1))
        {
            byDay.TryGetValue(d, out var v);
            days.Add(new SalesByDayRow { Date = d, SaleCount = v.Count, Total = v.Total });
        }

        var total = sales.Sum(s => s.Total);
        return new StoreReportResponse
        {
            From = fromDate,
            To = toDate,
            TimeZone = zone.Id,
            TotalSales = total,
            SaleCount = sales.Count,
            AverageTicket = sales.Count == 0 ? 0 : Math.Round(total / sales.Count, 2, MidpointRounding.AwayFromZero),
            CashSales = sales.Where(s => s.PaymentMethod == PaymentMethod.Cash).Sum(s => s.Total),
            CardSales = sales.Where(s => s.PaymentMethod == PaymentMethod.Card).Sum(s => s.Total),
            SalesByDay = days,
            TopProducts = products.Select(p => new SalesByProductRow { ProductId = p.ProductId, ProductName = p.ProductName, Quantity = p.Quantity, Revenue = p.Revenue }).ToList(),
            CashShifts = new CashShiftsReport
            {
                ShiftCount = shifts.Count,
                OpenCount = shifts.Count(s => s.IsOpen),
                TotalDifference = shifts.Sum(s => s.Difference ?? 0m),
                Shifts = shifts.Select(s => new CashShiftReportRow
                {
                    Id = s.Id,
                    CashierName = s.CashierName,
                    OpenedAt = DateTime.SpecifyKind(s.OpenedAtUtc, DateTimeKind.Utc),
                    ClosedAt = s.ClosedAtUtc is { } c ? DateTime.SpecifyKind(c, DateTimeKind.Utc) : null,
                    IsOpen = s.IsOpen,
                    OpeningBalance = s.OpeningBalance,
                    ExpectedBalance = s.ExpectedBalance,
                    ClosingBalance = s.ClosingBalance,
                    Difference = s.Difference,
                }).ToList(),
            },
            Stock = new StockReport
            {
                ActiveProducts = counts.ActiveProducts,
                OutOfStock = counts.OutOfStock,
                LowStock = counts.LowStock,
                LowStockItems = lowStock.Select(s => new StockReportRow { ProductId = s.ProductId, ProductName = s.ProductName, Stock = s.Stock, MinStock = s.MinStock }).ToList(),
            },
        };
    }

    private static DateTime LocalMidnightToUtc(DateOnly date, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return zone.IsInvalidTime(local) ? DateTime.SpecifyKind(local - zone.GetUtcOffset(local), DateTimeKind.Utc) : TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }
}
