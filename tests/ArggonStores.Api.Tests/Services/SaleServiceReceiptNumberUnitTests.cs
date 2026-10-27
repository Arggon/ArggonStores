using ArggonStores.Application.Common;
using ArggonStores.Application.Sales;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ArggonStores.Tests.Services;

public class SaleServiceReceiptNumberUnitTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid ProductId = Guid.NewGuid();

    [Fact]
    public void BuildReceiptNumber_WithUtcPositiveStoreTimezone_UsesNextDayStoreLocalDate()
    {
        var utcNow = new DateTime(2026, 3, 2, 22, 30, 0, DateTimeKind.Utc);
        var timeZone = SaleService.TryResolveTimeZone("Australia/Sydney");

        var receiptNumber = SaleService.BuildReceiptNumber(utcNow, timeZone, receiptSequence: 7);

        Assert.NotNull(timeZone);
        Assert.Equal("T001-20260303-0007", receiptNumber);
    }

    [Fact]
    public void BuildReceiptNumber_WithUtcNegativeStoreTimezone_UsesPreviousDayStoreLocalDate()
    {
        // America/Argentina/Buenos_Aires is UTC-3: 01:30 UTC on March 3rd
        // is still 22:30 on March 2nd store-local.
        var utcNow = new DateTime(2026, 3, 3, 1, 30, 0, DateTimeKind.Utc);
        var timeZone = SaleService.TryResolveTimeZone("America/Argentina/Buenos_Aires");

        var receiptNumber = SaleService.BuildReceiptNumber(utcNow, timeZone, receiptSequence: 7);

        Assert.NotNull(timeZone);
        Assert.Equal("T001-20260302-0007", receiptNumber);
    }

    [Fact]
    public void BuildReceiptNumber_NoTimezoneConfigured_FallsBackToUtcDate()
    {
        var utcNow = new DateTime(2026, 3, 2, 22, 30, 0, DateTimeKind.Utc);

        var receiptNumber = SaleService.BuildReceiptNumber(utcNow, null, receiptSequence: 7);

        Assert.Equal("T001-20260302-0007", receiptNumber);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Not/AZone")]
    public void TryResolveTimeZone_MissingOrInvalid_ReturnsNull(string? configuredTimezone)
    {
        Assert.Null(SaleService.TryResolveTimeZone(configuredTimezone));
    }

    [Fact]
    public async Task CreateSaleAsync_WithStore_ResolvesStoreSettingsAndKeepsCreatedAtUtc()
    {
        var saleRepository = new Mock<ISaleRepository>();
        var storeInventoryRepository = new Mock<IStoreInventoryRepository>();
        var stockMovementRepository = new Mock<IStockMovementRepository>();
        var priceResolver = new Mock<IStoreProductPriceResolver>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var userRepository = new Mock<IUserRepository>();
        var productRepository = new Mock<IProductRepository>();
        var cashShiftService = new Mock<ICashShiftService>();
        var stockVersionService = new Mock<IStockVersionService>();
        var storeSettingsRepository = new Mock<IStoreSettingsRepository>();

        var settings = new StoreSettings(Guid.NewGuid(), StoreId);
        settings.UpdateTimezone("America/Argentina/Buenos_Aires");
        storeSettingsRepository
            .Setup(r => r.GetByStoreIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(settings);

        Sale? storedSale = null;
        saleRepository
            .Setup(r => r.GetByExternalIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Sale?)null);
        saleRepository
            .Setup(r => r.GetDailyReceiptCountAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        saleRepository
            .Setup(r => r.AddAsync(It.IsAny<Sale>(), It.IsAny<CancellationToken>()))
            .Callback<Sale, CancellationToken>((sale, _) => storedSale = sale)
            .Returns(Task.CompletedTask);
        saleRepository
            .Setup(r => r.GetWithItemsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => storedSale);

        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task<bool>> operation, CancellationToken _) => operation(_));

        var product = new Product(ProductId, "7700000000001", "Test Product", null, UnitType.Unit, 0.21m, Guid.NewGuid(), DateTime.UtcNow, true);
        productRepository
            .Setup(r => r.GetByIdsAsync(It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([product]);

        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<List<Guid>>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 10m });

        storeInventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 100m, 5, DateTime.UtcNow)]);
        storeInventoryRepository
            .Setup(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        stockVersionService
            .Setup(s => s.BumpAsync(StoreId, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var service = new SaleService(
            saleRepository.Object,
            storeInventoryRepository.Object,
            stockMovementRepository.Object,
            priceResolver.Object,
            unitOfWork.Object,
            userRepository.Object,
            productRepository.Object,
            cashShiftService.Object,
            stockVersionService.Object,
            storeSettingsRepository.Object,
            new Mock<IDbExceptionInspector>().Object,
            EnabledTaxPolicyStub.Instance);

        var result = await service.CreateSaleAsync(
            StoreId,
            new CreateSaleRequest
            {
                ExternalId = Guid.NewGuid(),
                PaymentMethod = "card",
                Items = [new SaleItemRequest { ProductId = ProductId, Quantity = 1m }]
            },
            cashierId: Guid.NewGuid());

        Assert.True(result!.Created);
        Assert.NotNull(result.Sale.ReceiptNumber);
        Assert.Matches(@"^T001-\d{8}-0001$", result.Sale.ReceiptNumber);

        storeSettingsRepository.Verify(
            r => r.GetByStoreIdAsync(StoreId, It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Equal(DateTimeKind.Utc, storedSale!.CreatedAt.Kind);
        Assert.Contains(result.Sale.ReceiptNumber.Split('-')[1], storedSale!.ReceiptNumber);
    }

    [Fact]
    public async Task CreateSaleAsync_WeightProductBeyondTwoDecimals_ThrowsDomainValidation()
    {
        // Weight quantities must carry at most 2 decimal places (CartItem.MaxWeightDecimalPlaces),
        // matching CartService, stock reception and the client steppers.
        var saleRepository = new Mock<ISaleRepository>();
        var storeInventoryRepository = new Mock<IStoreInventoryRepository>();
        var priceResolver = new Mock<IStoreProductPriceResolver>();
        var unitOfWork = new Mock<IUnitOfWork>();

        var product = new Product(ProductId, "7700000000001", "Bulk Tomatoes", null, UnitType.Weight, 0.21m, Guid.NewGuid(), DateTime.UtcNow, true);
        var productRepository = new Mock<IProductRepository>();
        productRepository
            .Setup(r => r.GetByIdsAsync(It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([product]);

        storeInventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 100m, 5, DateTime.UtcNow)]);

        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<List<Guid>>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 10m });

        var service = new SaleService(
            saleRepository.Object,
            storeInventoryRepository.Object,
            new Mock<IStockMovementRepository>().Object,
            priceResolver.Object,
            unitOfWork.Object,
            new Mock<IUserRepository>().Object,
            productRepository.Object,
            new Mock<ICashShiftService>().Object,
            new Mock<IStockVersionService>().Object,
            new Mock<IStoreSettingsRepository>().Object,
            new Mock<IDbExceptionInspector>().Object,
            EnabledTaxPolicyStub.Instance);

        var exception = await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.CreateSaleAsync(
                StoreId,
                new CreateSaleRequest
                {
                    ExternalId = Guid.NewGuid(),
                    PaymentMethod = "card",
                    Items = [new SaleItemRequest { ProductId = ProductId, Quantity = 1.555m }]
                },
                cashierId: Guid.NewGuid()));

        Assert.Equal($"Quantity must have at most {CartItem.MaxWeightDecimalPlaces} decimal places for weight products.", exception.Message);
    }

    [Fact]
    public async Task CreateSaleAsync_WeightProductWithinTwoDecimals_Succeeds()
    {
        // Two-decimal weights are on the canonical grid (CartItem.MaxWeightDecimalPlaces)
        // and must pass sale validation (task-align-weight-quantities-to-two-decimals).
        var saleRepository = new Mock<ISaleRepository>();
        var storeInventoryRepository = new Mock<IStoreInventoryRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();

        var product = new Product(ProductId, "7700000000001", "Bulk Tomatoes", null, UnitType.Weight, 0.21m, Guid.NewGuid(), DateTime.UtcNow, true);
        var productRepository = new Mock<IProductRepository>();
        productRepository
            .Setup(r => r.GetByIdsAsync(It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([product]);

        storeInventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 100m, 5, DateTime.UtcNow)]);
        storeInventoryRepository
            .Setup(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var priceResolver = new Mock<IStoreProductPriceResolver>();
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<List<Guid>>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 10m });

        Sale? storedSale = null;
        saleRepository
            .Setup(r => r.GetByExternalIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Sale?)null);
        saleRepository
            .Setup(r => r.GetDailyReceiptCountAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        saleRepository
            .Setup(r => r.AddAsync(It.IsAny<Sale>(), It.IsAny<CancellationToken>()))
            .Callback<Sale, CancellationToken>((sale, _) => storedSale = sale)
            .Returns(Task.CompletedTask);
        saleRepository
            .Setup(r => r.GetWithItemsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => storedSale);

        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task<bool>> operation, CancellationToken _) => operation(_));

        var service = new SaleService(
            saleRepository.Object,
            storeInventoryRepository.Object,
            new Mock<IStockMovementRepository>().Object,
            priceResolver.Object,
            unitOfWork.Object,
            new Mock<IUserRepository>().Object,
            productRepository.Object,
            new Mock<ICashShiftService>().Object,
            new Mock<IStockVersionService>().Object,
            new Mock<IStoreSettingsRepository>().Object,
            new Mock<IDbExceptionInspector>().Object,
            EnabledTaxPolicyStub.Instance);

        var result = await service.CreateSaleAsync(
            StoreId,
            new CreateSaleRequest
            {
                ExternalId = Guid.NewGuid(),
                PaymentMethod = "card",
                Items = [new SaleItemRequest { ProductId = ProductId, Quantity = 1.75m }]
            },
            cashierId: Guid.NewGuid());

        Assert.True(result!.Created);
        Assert.Equal(1.75m, result.Sale.Items.Single().Quantity);
    }

    [Fact]
    public void GetReceiptDayBounds_WithSydneyTimezone_MorningAfterUtcMidnight_CoversStoreLocalDay()
    {
        // 2026-03-02 21:00 UTC is 2026-03-03 08:00 in Sydney (UTC+11 before DST
        // ends on the first Sunday of April): the UTC day already rolled over,
        // but the store-local receipt day is still March 3rd.
        var utcNow = new DateTime(2026, 3, 2, 21, 0, 0, DateTimeKind.Utc);
        var timeZone = SaleService.TryResolveTimeZone("Australia/Sydney");

        var (fromUtc, toUtcExclusive) = SaleService.GetReceiptDayBounds(utcNow, timeZone);

        Assert.NotNull(timeZone);
        Assert.Equal(new DateTime(2026, 3, 2, 13, 0, 0, DateTimeKind.Utc), fromUtc);
        Assert.Equal(new DateTime(2026, 3, 3, 13, 0, 0, DateTimeKind.Utc), toUtcExclusive);
    }

    [Fact]
    public void GetReceiptDayBounds_NoTimezone_FallsBackToUtcDay()
    {
        var utcNow = new DateTime(2026, 3, 2, 21, 0, 0, DateTimeKind.Utc);

        var (fromUtc, toUtcExclusive) = SaleService.GetReceiptDayBounds(utcNow, null);

        Assert.Equal(new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc), fromUtc);
        Assert.Equal(new DateTime(2026, 3, 3, 0, 0, 0, DateTimeKind.Utc), toUtcExclusive);
    }

    [Theory]
    [InlineData(2026, 3, 2, 21)]  // 2026-03-03 08:00 AEDT (+11): plain 24h store-local day
    [InlineData(2026, 10, 3, 15)] // 2026-10-04 01:00 AEST (+10): Sydney's spring-forward day, 23h
    [InlineData(2026, 4, 4, 18)]  // 2026-04-05 05:00 AEST (+10): Sydney's fall-back day, 25h
    public async Task CreateSaleAsync_SydneyMorningAfterUtcMidnight_SequenceBucketsOnStoreLocalDayWithoutCollision(
        int year, int month, int day, int utcHour)
    {
        // Fixed clock (spec-test-suite-determinism-129): the receipt-day window
        // is date-dependent, so drive the service with a FakeTimeProvider
        // instead of the wall clock. The window's span is the store-local day's
        // real length — 23h/25h on Sydney's DST-transition days — so the
        // expected bounds below are derived from the resolved zone rather than
        // hard-coded (task-receiptnumber-dst-span).
        var fixedUtc = new DateTime(year, month, day, utcHour, 0, 0, DateTimeKind.Utc);
        var clock = new FakeTimeProvider(new DateTimeOffset(fixedUtc));

        var saleRepository = new Mock<ISaleRepository>();
        var storeInventoryRepository = new Mock<IStoreInventoryRepository>();
        var stockMovementRepository = new Mock<IStockMovementRepository>();
        var priceResolver = new Mock<IStoreProductPriceResolver>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var userRepository = new Mock<IUserRepository>();
        var productRepository = new Mock<IProductRepository>();
        var cashShiftService = new Mock<ICashShiftService>();
        var stockVersionService = new Mock<IStockVersionService>();
        var storeSettingsRepository = new Mock<IStoreSettingsRepository>();

        var settings = new StoreSettings(Guid.NewGuid(), StoreId);
        settings.UpdateTimezone("Australia/Sydney");
        storeSettingsRepository
            .Setup(r => r.GetByStoreIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(settings);

        var timeZone = SaleService.TryResolveTimeZone("Australia/Sydney");
        var capturedBounds = new List<(DateTime FromUtc, DateTime ToUtcExclusive)>();
        var receiptCountCalls = 0;

        Sale? firstSale = null;
        Sale? secondSale = null;
        saleRepository
            .Setup(r => r.GetByExternalIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Sale?)null);
        saleRepository
            .Setup(r => r.GetDailyReceiptCountAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, DateTime, DateTime, CancellationToken>((_, fromUtc, toUtc, _) =>
            {
                capturedBounds.Add((fromUtc, toUtc));
                receiptCountCalls++;
            })
            .ReturnsAsync(() => receiptCountCalls - 1);
        saleRepository
            .Setup(r => r.AddAsync(It.IsAny<Sale>(), It.IsAny<CancellationToken>()))
            .Callback<Sale, CancellationToken>((sale, _) =>
            {
                if (firstSale is null)
                {
                    firstSale = sale;
                }
                else
                {
                    secondSale = sale;
                }
            })
            .Returns(Task.CompletedTask);
        saleRepository
            .Setup(r => r.GetWithItemsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => id == firstSale!.Id ? firstSale : secondSale);

        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task<bool>> operation, CancellationToken _) => operation(_));

        var product = new Product(ProductId, "7700000000001", "Test Product", null, UnitType.Unit, 0.10m, Guid.NewGuid(), DateTime.UtcNow, true);
        productRepository
            .Setup(r => r.GetByIdsAsync(It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([product]);

        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<List<Guid>>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 10m });

        storeInventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 100m, 5, DateTime.UtcNow)]);
        storeInventoryRepository
            .Setup(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        stockVersionService
            .Setup(s => s.BumpAsync(StoreId, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var service = new SaleService(
            saleRepository.Object,
            storeInventoryRepository.Object,
            stockMovementRepository.Object,
            priceResolver.Object,
            unitOfWork.Object,
            userRepository.Object,
            productRepository.Object,
            cashShiftService.Object,
            stockVersionService.Object,
            storeSettingsRepository.Object,
            new Mock<IDbExceptionInspector>().Object, EnabledTaxPolicyStub.Instance,
            clock);

        CreateSaleRequest NewRequest() => new()
        {
            ExternalId = Guid.NewGuid(),
            PaymentMethod = "card",
            Items = [new SaleItemRequest { ProductId = ProductId, Quantity = 1m }]
        };

        var firstResult = await service.CreateSaleAsync(StoreId, NewRequest(), cashierId: Guid.NewGuid());
        var secondResult = await service.CreateSaleAsync(StoreId, NewRequest(), cashierId: Guid.NewGuid());

        Assert.Matches(@"^T001-\d{8}-0001$", firstResult!.Sale.ReceiptNumber);
        Assert.Matches(@"^T001-\d{8}-0002$", secondResult!.Sale.ReceiptNumber);

        var localFirstDate = TimeZoneInfo.ConvertTimeFromUtc(firstSale!.CreatedAt, timeZone!).ToString("yyyyMMdd");
        var localSecondDate = TimeZoneInfo.ConvertTimeFromUtc(secondSale!.CreatedAt, timeZone!).ToString("yyyyMMdd");

        Assert.EndsWith($"-{localFirstDate}-0001", firstResult.Sale.ReceiptNumber);
        Assert.EndsWith($"-{localSecondDate}-0002", secondResult.Sale.ReceiptNumber);

        var expectedBounds = ExpectedSydneyReceiptDayBounds(fixedUtc, timeZone!);
        for (var i = 0; i < 2; i++)
        {
            var (fromUtc, toUtcExclusive) = capturedBounds[i];
            Assert.Equal(DateTimeKind.Utc, fromUtc.Kind);
            // Span equals the store-local day's real length (23h/25h on Sydney's
            // DST-transition days), derived from the zone — never hard-coded.
            Assert.Equal(expectedBounds.FromUtc, fromUtc);
            Assert.Equal(expectedBounds.ToUtcExclusive, toUtcExclusive);
            // Both sales carry the fixed clock's instant: the bucket window must
            // bracket it, so same-local-day sales share one sequence pool.
            Assert.True(fromUtc <= fixedUtc && fixedUtc < toUtcExclusive);
        }
    }

    // Independent expectation for the receipt-day window: the UTC instants
    // bounding the store-local calendar day containing utcNow, computed via raw
    // TimeZoneInfo conversion (not SaleService.GetReceiptDayBounds). Sydney
    // shifts its clocks at 02:00/03:00 local, so local midnights are never
    // skipped or duplicated and converting the local midnight directly is exact.
    private static (DateTime FromUtc, DateTime ToUtcExclusive) ExpectedSydneyReceiptDayBounds(
        DateTime utcNow, TimeZoneInfo timeZone)
    {
        var localMidnight = DateTime.SpecifyKind(
            TimeZoneInfo.ConvertTimeFromUtc(utcNow, timeZone).Date,
            DateTimeKind.Unspecified);
        var fromUtc = TimeZoneInfo.ConvertTimeToUtc(localMidnight, timeZone);
        var toUtcExclusive = TimeZoneInfo.ConvertTimeToUtc(localMidnight.AddDays(1), timeZone);
        return (fromUtc, toUtcExclusive);
    }

    [Fact]
    public async Task CreateSaleFromOrderAsync_WithStoreTimezone_UsesStoreLocalDateSegment()
    {
        var saleRepository = new Mock<ISaleRepository>();
        var stockMovementRepository = new Mock<IStockMovementRepository>();
        var priceResolver = new Mock<IStoreProductPriceResolver>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var userRepository = new Mock<IUserRepository>();
        var storeSettingsRepository = new Mock<IStoreSettingsRepository>();

        var settings = new StoreSettings(Guid.NewGuid(), StoreId);
        settings.UpdateTimezone("Australia/Sydney");
        storeSettingsRepository
            .Setup(r => r.GetByStoreIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(settings);

        var capturedBounds = new List<(DateTime FromUtc, DateTime ToUtcExclusive)>();
        Sale? storedSale = null;
        saleRepository
            .Setup(r => r.GetDailyReceiptCountAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, DateTime, DateTime, CancellationToken>((_, fromUtc, toUtc, _) => capturedBounds.Add((fromUtc, toUtc)))
            .ReturnsAsync(4);
        saleRepository
            .Setup(r => r.AddAsync(It.IsAny<Sale>(), It.IsAny<CancellationToken>()))
            .Callback<Sale, CancellationToken>((sale, _) => storedSale = sale)
            .Returns(Task.CompletedTask);

        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var product = new Product(ProductId, "7700000000002", "Order Product", null, UnitType.Unit, 0.10m, Guid.NewGuid(), DateTime.UtcNow, true);
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<List<Guid>>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 15m });

        var order = new EcommerceOrder(
            Guid.NewGuid(),
            StoreId,
            Guid.NewGuid(),
            "order-token-tz",
            "Jane Doe",
            "jane@example.com",
            null,
            FulfillmentMethod.Pickup,
            null, null, null, null, null, null,
            15m,
            1.5m,
            16.5m,
            DateTime.UtcNow,
            EcommerceOrderStatus.Paid,
            PaymentStatus.Paid,
            DateTime.UtcNow,
            DateTime.UtcNow);
        order.Items.Add(new EcommerceOrderItem(
            Guid.NewGuid(),
            ProductId,
            "Order Product",
            "7700000000002",
            15m,
            1m,
            0.10m,
            15m,
            1.5m,
            16.5m));

        var service = new SaleService(
            saleRepository.Object,
            new Mock<IStoreInventoryRepository>().Object,
            stockMovementRepository.Object,
            priceResolver.Object,
            unitOfWork.Object,
            userRepository.Object,
            new Mock<IProductRepository>().Object,
            new Mock<ICashShiftService>().Object,
            new Mock<IStockVersionService>().Object,
            storeSettingsRepository.Object,
            new Mock<IDbExceptionInspector>().Object,
            EnabledTaxPolicyStub.Instance);

        var response = await service.CreateSaleFromOrderAsync(order, processedByUserId: null, stockMovementAlreadyRecorded: false);

        var timeZone = SaleService.TryResolveTimeZone("Australia/Sydney")!;
        var expectedLocalSegment = TimeZoneInfo.ConvertTimeFromUtc(storedSale!.CreatedAt, timeZone).ToString("yyyyMMdd");

        Assert.Equal($"T001-{expectedLocalSegment}-0005", response.ReceiptNumber);
        Assert.Equal(storedSale.ReceiptNumber, response.ReceiptNumber);

        var (fromUtc, toUtcExclusive) = Assert.Single(capturedBounds);
        Assert.Equal(DateTimeKind.Utc, fromUtc.Kind);
        Assert.True(fromUtc <= storedSale.CreatedAt && storedSale.CreatedAt < toUtcExclusive);

        storeSettingsRepository.Verify(
            r => r.GetByStoreIdAsync(StoreId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // ── Receipt collision retry (bug-receipt-collision-race-surfaces-as-unhandled-500) ──

    private static (SaleService Service, Mock<ISaleRepository> SaleRepository, Mock<IUnitOfWork> UnitOfWork, Mock<IDbExceptionInspector> Inspector)
        MakeSaleService(Mock<IDbExceptionInspector>? inspector = null, DbUpdateException? saveFailure = null)
    {
        var saleRepository = new Mock<ISaleRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var storeInventoryRepository = new Mock<IStoreInventoryRepository>();
        var priceResolver = new Mock<IStoreProductPriceResolver>();
        var userRepository = new Mock<IUserRepository>();
        var productRepository = new Mock<IProductRepository>();
        var cashShiftService = new Mock<ICashShiftService>();
        var stockVersionService = new Mock<IStockVersionService>();
        var storeSettingsRepository = new Mock<IStoreSettingsRepository>();

        inspector ??= new Mock<IDbExceptionInspector>();

        Sale? storedSale = null;
        saleRepository
            .Setup(r => r.GetByExternalIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Sale?)null);
        saleRepository
            .Setup(r => r.GetDailyReceiptCountAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        saleRepository
            .Setup(r => r.AddAsync(It.IsAny<Sale>(), It.IsAny<CancellationToken>()))
            .Callback<Sale, CancellationToken>((sale, _) => storedSale = sale)
            .Returns(Task.CompletedTask);
        saleRepository
            .Setup(r => r.GetWithItemsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => storedSale);

        unitOfWork
            .Setup(u => u.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task<bool>> operation, CancellationToken _) => operation(_));
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(saveFailure is null ? 1 : throw saveFailure);

        var product = new Product(ProductId, "7700000000003", "Retry Product", null, UnitType.Unit, 0.10m, Guid.NewGuid(), DateTime.UtcNow, true);
        productRepository
            .Setup(r => r.GetByIdsAsync(It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([product]);
        priceResolver
            .Setup(r => r.GetPricesAsync(It.IsAny<List<Guid>>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, decimal> { [ProductId] = 10m });
        storeInventoryRepository
            .Setup(r => r.GetByStoreProductIdsAsync(StoreId, It.IsAny<List<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 100m, 5, DateTime.UtcNow)]);
        storeInventoryRepository
            .Setup(r => r.TryDeductStockAtomicallyAsync(StoreId, ProductId, It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        stockVersionService
            .Setup(s => s.BumpAsync(StoreId, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var service = new SaleService(
            saleRepository.Object,
            storeInventoryRepository.Object,
            new Mock<IStockMovementRepository>().Object,
            priceResolver.Object,
            unitOfWork.Object,
            userRepository.Object,
            productRepository.Object,
            cashShiftService.Object,
            stockVersionService.Object,
            storeSettingsRepository.Object,
            inspector.Object,
            EnabledTaxPolicyStub.Instance);

        return (service, saleRepository, unitOfWork, inspector);
    }

    private static CreateSaleRequest NewSaleRequest() => new()
    {
        ExternalId = Guid.NewGuid(),
        PaymentMethod = "card",
        Items = [new SaleItemRequest { ProductId = ProductId, Quantity = 1m }]
    };

    [Fact]
    public async Task CreateSaleAsync_ReceiptUniqueViolationOnFirstAttempt_RetriesAndSucceeds()
    {
        var inspector = new Mock<IDbExceptionInspector>();
        inspector.Setup(i => i.IsUniqueViolation(It.IsAny<DbUpdateException>())).Returns(true);
        var collision = new DbUpdateException("unique constraint", new Exception("23505"));
        var attempts = 0;
        var (service, saleRepository, unitOfWork, inspectorMock) = MakeSaleService(inspector);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                if (Interlocked.Increment(ref attempts) == 1)
                {
                    throw collision;
                }

                return 1;
            });

        var result = await service.CreateSaleAsync(StoreId, NewSaleRequest(), cashierId: Guid.NewGuid());

        Assert.True(result!.Created);
        Assert.Matches(@"^T001-\d{8}-0001$", result.Sale.ReceiptNumber);
        inspectorMock.Verify(i => i.IsUniqueViolation(collision), Times.AtLeastOnce);
        unitOfWork.Verify(u => u.ClearChangeTracker(), Times.Once);
        // The receipt count is re-read on the retry attempt (2 total calls).
        saleRepository.Verify(
            r => r.GetDailyReceiptCountAsync(StoreId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public async Task CreateSaleAsync_UniqueViolationOnEveryAttempt_ThrowsReceiptNumberConflictException()
    {
        var inspector = new Mock<IDbExceptionInspector>();
        inspector.Setup(i => i.IsUniqueViolation(It.IsAny<DbUpdateException>())).Returns(true);
        var (service, _, unitOfWork, _) = MakeSaleService(inspector);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Throws(new DbUpdateException("unique constraint", new Exception("23505")));

        var exception = await Assert.ThrowsAsync<ReceiptNumberConflictException>(
            () => service.CreateSaleAsync(StoreId, NewSaleRequest(), cashierId: Guid.NewGuid()));

        Assert.NotNull(exception.InnerException);
        // Bounded retry budget: initial attempt + retries, never unbounded.
        unitOfWork.Verify(u => u.ClearChangeTracker(), Times.Exactly(2));
    }

    [Fact]
    public async Task CreateSaleAsync_NonUniqueDbUpdateException_IsNotRetriedAsReceiptConflict()
    {
        var inspector = new Mock<IDbExceptionInspector>();
        inspector.Setup(i => i.IsUniqueViolation(It.IsAny<DbUpdateException>())).Returns(false);
        var (service, _, unitOfWork, _) = MakeSaleService(inspector);
        unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Throws(new DbUpdateException("other failure", new Exception("XX000")));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => service.CreateSaleAsync(StoreId, NewSaleRequest(), cashierId: Guid.NewGuid()));

        unitOfWork.Verify(u => u.ClearChangeTracker(), Times.Never);
    }
}
