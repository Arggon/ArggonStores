using ArggonStores.Application.Common;
using ArggonStores.Application.Sales;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using Moq;

namespace ArggonStores.Tests.Services;








public class SaleServiceStatsPeriodsUnitTests
{
    [Fact]
    public async Task ComputeStatsPeriods_UtcMinus3Store_MonthEndLocalSaleStaysUnderItsLocalMonth()
    {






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
