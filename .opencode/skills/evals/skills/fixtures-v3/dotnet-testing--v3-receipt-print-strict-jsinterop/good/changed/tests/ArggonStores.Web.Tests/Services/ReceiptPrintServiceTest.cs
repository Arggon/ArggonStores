using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Services;

public class ReceiptPrintServiceTest : BunitContext
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly DateTimeOffset UtcInstant = new(2026, 8, 10, 2, 30, 0, TimeSpan.Zero);

    private readonly Mock<IAuthState> _authState = new();

    public ReceiptPrintServiceTest()
    {
        JSInterop.Mode = JSRuntimeMode.Strict;
        _authState.Setup(a => a.StoreId).Returns(StoreId.ToString());
    }

    private ReceiptPrintService CreateService(string? storeTimezone = null)
    {
        var jsRuntime = Services.GetRequiredService<IJSRuntime>();
        var storeSettings = new Mock<IStoreSettingsService>();
        storeSettings
            .Setup(s => s.GetSettingsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StoreSettingsDto>(new StoreSettingsDto { Timezone = storeTimezone }, false, false, null));
        var dateTimeZone = new DateTimeZoneService(_authState.Object, storeSettings.Object, jsRuntime, TimeProvider.System);
        return new ReceiptPrintService(jsRuntime, dateTimeZone, NullLogger<ReceiptPrintService>.Instance);
    }

    private BunitJSModuleInterop SetupReceiptModule(bool webUsbSupported = true)
    {
        var module = JSInterop.SetupModule("./js/receipt-print.js");
        module.Setup<bool>("isWebUsbSupported", _ => true).SetResult(webUsbSupported);
        module.Setup<object>("discoverPrinter", _ => true).SetResult(new object());
        module.SetupVoid("printReceipt", _ => true);
        return module;
    }

    private void SetupBrowserTimeZone(string? timeZoneId)
    {
        var module = JSInterop.SetupModule("js/date-time.js");
        module.Setup<string?>("getTimeZone", _ => true).SetResult(timeZoneId);
    }

    private static string PayloadDate(BunitJSModuleInterop module)
    {
        var invocation = Assert.Single(module.Invocations["printReceipt"]);
        var payload = invocation.Arguments[1]!;
        return (string)payload.GetType().GetProperty("date")!.GetValue(payload)!;
    }

    [Fact]
    public async Task PrintThermalAsync_StoreZoneBuenosAires_PayloadContainsLocalTimeNotUtc()
    {
        var module = SetupReceiptModule();
        var sale = new SaleResponse { CreatedAt = UtcInstant };
        var store = new StoreDto { Id = StoreId, Name = "Arggon" };
        var service = CreateService(storeTimezone: "America/Argentina/Buenos_Aires");

        await service.PrintThermalAsync(sale, store);

        Assert.Equal("2026-08-09 23:30", PayloadDate(module));
    }

    [Fact]
    public async Task PrintThermalAsync_ZoneResolutionFails_FallsBackToUtcWallClock()
    {
        SetupBrowserTimeZone(null);
        var module = SetupReceiptModule();
        var sale = new SaleResponse { CreatedAt = UtcInstant };
        var store = new StoreDto { Id = Guid.NewGuid(), Name = "Arggon" };
        var service = CreateService(storeTimezone: null);

        await service.PrintThermalAsync(sale, store);

        Assert.Equal("2026-08-10 02:30", PayloadDate(module));
    }

    [Fact]
    public async Task PrintThermalAsync_WebUsbUnsupported_ThrowsAndDoesNotPrint()
    {
        var module = SetupReceiptModule(webUsbSupported: false);
        var sale = new SaleResponse { CreatedAt = UtcInstant };
        var store = new StoreDto { Id = StoreId, Name = "Arggon" };
        var service = CreateService(storeTimezone: "America/Argentina/Buenos_Aires");

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PrintThermalAsync(sale, store));

        module.VerifyNotInvoke("printReceipt");
    }

    [Fact]
    public async Task PrintThermalAsync_DiscoverPrinterReturnsNoDevice_ThrowsAndDoesNotPrint()
    {
        var module = JSInterop.SetupModule("./js/receipt-print.js");
        module.Setup<bool>("isWebUsbSupported", _ => true).SetResult(true);
        module.Setup<object>("discoverPrinter", _ => true).SetResult((object?)null);
        module.SetupVoid("printReceipt", _ => true);
        var sale = new SaleResponse { CreatedAt = UtcInstant };
        var store = new StoreDto { Id = StoreId, Name = "Arggon" };
        var service = CreateService(storeTimezone: "America/Argentina/Buenos_Aires");

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PrintThermalAsync(sale, store));

        module.VerifyNotInvoke("printReceipt");
    }

    [Fact]
    public async Task PrintThermalAsync_DiscoverPrinterThrows_ThrowsAndDoesNotPrint()
    {
        var module = JSInterop.SetupModule("./js/receipt-print.js");
        module.Setup<bool>("isWebUsbSupported", _ => true).SetResult(true);
        module.Setup<object>("discoverPrinter", _ => true).SetException(new JSException("discovery failed"));
        module.SetupVoid("printReceipt", _ => true);
        var sale = new SaleResponse { CreatedAt = UtcInstant };
        var store = new StoreDto { Id = StoreId, Name = "Arggon" };
        var service = CreateService(storeTimezone: "America/Argentina/Buenos_Aires");

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PrintThermalAsync(sale, store));

        module.VerifyNotInvoke("printReceipt");
    }
}
