using ArggonStores.Application.Reports;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ArggonStores.Tests.Services;

public class ReportServiceTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private readonly Mock<IReportsRepository> _repo = new();
    private readonly Mock<IStoreSettingsRepository> _settings = new();

    private ReportService Create(DateTime utcNow, List<ReportSaleRow>? sales = null)
    {
        _settings.Setup(s => s.GetByStoreIdAsync(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync((StoreSettings?)null);
        _repo.Setup(r => r.GetCompletedSalesAsync(StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(sales ?? []);
        _repo.Setup(r => r.GetTopProductsAsync(StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _repo.Setup(r => r.GetShiftsAsync(StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ReportShiftRow(Guid.NewGuid(), "Ana", utcNow, null, true, 1000m, 1000m, null, null),
                           new ReportShiftRow(Guid.NewGuid(), "Beto", utcNow, utcNow, false, 1000m, 1500m, 1480m, -20m)]);
        _repo.Setup(r => r.GetLowStockAsync(StoreId, It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _repo.Setup(r => r.GetStockCountsAsync(StoreId, It.IsAny<CancellationToken>())).ReturnsAsync((10, 1, 2));
        return new ReportService(_repo.Object, _settings.Object, new FakeTimeProvider(new DateTimeOffset(utcNow, TimeSpan.Zero)));
    }

    [Fact]
    public async Task DefaultRange_IsLastSevenStoreLocalDays_WithFallbackArgentinaZone()
    {
        // 2026-10-15 01:00 UTC is still 2026-10-14 22:00 in Buenos Aires.
        var svc = Create(new DateTime(2026, 10, 15, 1, 0, 0, DateTimeKind.Utc));
        var r = await svc.GetAsync(StoreId, null, null);
        Assert.Equal(new DateOnly(2026, 10, 14), r.To);
        Assert.Equal(new DateOnly(2026, 10, 8), r.From);
        Assert.Equal(7, r.SalesByDay.Count);
        _repo.Verify(x => x.GetCompletedSalesAsync(StoreId, new DateTime(2026, 10, 8, 3, 0, 0, DateTimeKind.Utc), new DateTime(2026, 10, 15, 3, 0, 0, DateTimeKind.Utc), It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task SalesAreBucketedByLocalDay_AndTotalsComputed()
    {
        var svc = Create(new DateTime(2026, 10, 15, 15, 0, 0, DateTimeKind.Utc),
        [
            new(new DateTime(2026, 10, 15, 2, 30, 0, DateTimeKind.Utc), 100m, PaymentMethod.Cash), // 14/10 23:30 local
            new(new DateTime(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc), 250m, PaymentMethod.Card),
            new(new DateTime(2026, 10, 15, 13, 0, 0, DateTimeKind.Utc), 50m, PaymentMethod.Cash),
        ]);
        var r = await svc.GetAsync(StoreId, new DateOnly(2026, 10, 14), new DateOnly(2026, 10, 15));
        Assert.Equal(2, r.SalesByDay.Count);
        Assert.Equal(100m, r.SalesByDay[0].Total);
        Assert.Equal(1, r.SalesByDay[0].SaleCount);
        Assert.Equal(300m, r.SalesByDay[1].Total);
        Assert.Equal(400m, r.TotalSales);
        Assert.Equal(3, r.SaleCount);
        Assert.Equal(133.33m, r.AverageTicket);
        Assert.Equal(150m, r.CashSales);
        Assert.Equal(250m, r.CardSales);
        Assert.Equal(2, r.CashShifts.ShiftCount);
        Assert.Equal(1, r.CashShifts.OpenCount);
        Assert.Equal(-20m, r.CashShifts.TotalDifference);
        Assert.Equal(1, r.Stock.OutOfStock);
    }

    [Fact]
    public async Task InvalidRanges_Throw()
    {
        var svc = Create(new DateTime(2026, 10, 15, 15, 0, 0, DateTimeKind.Utc));
        await Assert.ThrowsAsync<ReportRangeException>(() => svc.GetAsync(StoreId, new DateOnly(2026, 10, 10), new DateOnly(2026, 10, 1)));
        await Assert.ThrowsAsync<ReportRangeException>(() => svc.GetAsync(StoreId, new DateOnly(2024, 1, 1), new DateOnly(2026, 10, 1)));
    }
}
