using ArggonStores.Application.Common;
using ArggonStores.Application.Sales;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using Moq;

namespace ArggonStores.Tests.Services;

// Unit pins for the sales-stats month buckets (task storelocal-bounds-siblings,
// same mechanism PR #600 fixed for the sales-history filter and the dashboard
// turnover windows): with a configured store timezone the current month bucket
// starts at the store-local midnight of the 1st, so a sale at month-end 23:30
// local stays under its local month instead of leaking into the next UTC
// month's bucket. Stores without a resolvable timezone keep the legacy UTC
// month buckets.
public class SaleServiceStatsPeriodsUnitTests
{
    [Fact]
    public async Task ComputeStatsPeriods_UtcMinus3Store_MonthEndLocalSaleStaysUnderItsLocalMonth()
    {
        // nowUtc = 2026-10-01 05:00 UTC is 2026-10-01 02:00 store-local, so the
        // current LOCAL month starts at 2026-10-01 00:00 local = 03:00 UTC. A
        // sale at 2026-09-30 23:30 local (= 2026-10-01 02:30 UTC — the last
        // instants of the local September) is BEFORE that start: under the
        // legacy UTC-month bucket (start 00:00 UTC) it wrongly inflated the
        // October bucket — the leak this pins.
        var nowUtc = new DateTime(2026, 10, 1, 5, 0, 0, DateTimeKind.Utc);
        var monthEndLocalSaleUtc = new DateTime(2026, 10, 1, 2, 30, 0, DateTimeKind.Utc);

        var periods = await CreateServiceWithTimezone("America/Argentina/Buenos_Aires")
            .ComputeStatsPeriodsAsync(Guid.NewGuid(), nowUtc, CancellationToken.None);

        Assert.Equal(new DateTime(2026, 10, 1, 3, 0, 0, DateTimeKind.Utc), periods.CurrentStartUtc);
        Assert.False(monthEndLocalSaleUtc >= periods.CurrentStartUtc);
        Assert.Equal(new DateTime(2026, 9, 1, 3, 0, 0, DateTimeKind.Utc), periods.PreviousStartUtc);
    }

    [Fact]
    public async Task ComputeStatsPeriods_UtcMinus3Store_PreviousBucketKeepsMonthToDateAlignment()
    {
        // nowUtc = 2026-10-03 14:30 UTC is 11:30 store-local on the 3rd: the
        // previous bucket covers the first 3 whole local days of September
        // (Sep 1 00:00 → Sep 4 00:00 local), mirroring the legacy
        // prevMonthStart.AddDays(now.Day) alignment on the local calendar.
        var nowUtc = new DateTime(2026, 10, 3, 14, 30, 0, DateTimeKind.Utc);

        var periods = await CreateServiceWithTimezone("America/Argentina/Buenos_Aires")
            .ComputeStatsPeriodsAsync(Guid.NewGuid(), nowUtc, CancellationToken.None);

        Assert.Equal(new DateTime(2026, 9, 1, 3, 0, 0, DateTimeKind.Utc), periods.PreviousStartUtc);
        Assert.Equal(new DateTime(2026, 9, 4, 3, 0, 0, DateTimeKind.Utc), periods.PreviousEndUtc);
        Assert.True(periods.PreviousStartUtc < periods.PreviousEndUtc);
    }

    [Fact]
    public async Task ComputeStatsPeriods_NoTimezone_KeepsLegacyUtcMonthBuckets()
    {
        var nowUtc = new DateTime(2026, 10, 3, 14, 30, 0, DateTimeKind.Utc);

        var periods = await CreateService().ComputeStatsPeriodsAsync(null, nowUtc, CancellationToken.None);

        Assert.Equal(new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc), periods.CurrentStartUtc);
        Assert.Equal(new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc), periods.PreviousStartUtc);
        Assert.Equal(new DateTime(2026, 9, 4, 0, 0, 0, DateTimeKind.Utc), periods.PreviousEndUtc);
        Assert.Equal(nowUtc, periods.NowUtc);
    }

    [Fact]
    public async Task ComputeStatsPeriods_UnresolvableTimezone_FallsBackToLegacyUtcMonthBuckets()
    {
        var nowUtc = new DateTime(2026, 10, 3, 14, 30, 0, DateTimeKind.Utc);

        var periods = await CreateServiceWithTimezone("Mars/Olympus_Mons")
            .ComputeStatsPeriodsAsync(Guid.NewGuid(), nowUtc, CancellationToken.None);

        Assert.Equal(new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc), periods.CurrentStartUtc);
        Assert.Equal(new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc), periods.PreviousStartUtc);
    }

    private static SaleService CreateService()
    {
        return new SaleService(
            new Mock<ISaleRepository>().Object,
            new Mock<IStoreInventoryRepository>().Object,
            new Mock<IStockMovementRepository>().Object,
            new Mock<IStoreProductPriceResolver>().Object,
            new Mock<IUnitOfWork>().Object,
            new Mock<IUserRepository>().Object,
            new Mock<IProductRepository>().Object,
            new Mock<ICashShiftService>().Object,
            new Mock<IStockVersionService>().Object,
            new Mock<IStoreSettingsRepository>().Object,
            new Mock<IDbExceptionInspector>().Object,
            EnabledTaxPolicyStub.Instance);
    }

    private static SaleService CreateServiceWithTimezone(string timezone)
    {
        var storeId = Guid.NewGuid();
        var settings = new StoreSettings(Guid.NewGuid(), storeId);
        settings.UpdateTimezone(timezone);

        var settingsRepository = new Mock<IStoreSettingsRepository>();
        settingsRepository
            .Setup(r => r.GetByStoreIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(settings);

        return new SaleService(
            new Mock<ISaleRepository>().Object,
            new Mock<IStoreInventoryRepository>().Object,
            new Mock<IStockMovementRepository>().Object,
            new Mock<IStoreProductPriceResolver>().Object,
            new Mock<IUnitOfWork>().Object,
            new Mock<IUserRepository>().Object,
            new Mock<IProductRepository>().Object,
            new Mock<ICashShiftService>().Object,
            new Mock<IStockVersionService>().Object,
            settingsRepository.Object,
            new Mock<IDbExceptionInspector>().Object,
            EnabledTaxPolicyStub.Instance);
    }
}
