using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
namespace ArggonStores.Web.Tests.Services;

public class ReceiptPrintServiceTest
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly DateTimeOffset UtcInstant = new(2026, 8, 10, 2, 30, 0, TimeSpan.Zero);

    private readonly Mock<IJSRuntime> _jsRuntime = new();
    private readonly Mock<IJSObjectReference> _module = new();
    private readonly Mock<IApiClient> _apiClient = new();
    private readonly Mock<IQueryCacheService> _queryCache = new();
    private readonly Mock<IAuthState> _authState = new();

    public ReceiptPrintServiceTest()
    {
        _authState.Setup(a => a.StoreId).Returns(StoreId.ToString());
        _jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]>()))
            .ReturnsAsync(_module.Object);
        _module
            .Setup(m => m.InvokeAsync<bool>("isWebUsbSupported", It.IsAny<object?[]?>()))
            .ReturnsAsync(true);
        _module
            .Setup(m => m.InvokeAsync<object>("discoverPrinter", It.IsAny<object?[]?>()))
            .ReturnsAsync(new object());
    }

    private ReceiptPrintService CreateService(string? storeTimezone = null)
    {
        var settings = new StoreSettingsDto { Timezone = storeTimezone };
        _queryCache
            .Setup(c => c.GetOrFetchAsync<StoreSettingsDto>(
                It.IsAny<string>(),
                It.IsAny<Func<Task<StoreSettingsDto>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StoreSettingsDto>(settings, false, false, null));

        var dateTimeZone = new DateTimeZoneService(
            _authState.Object,
            new StoreSettingsService(_apiClient.Object, _queryCache.Object, _authState.Object),
            _jsRuntime.Object,
            TimeProvider.System);

        return new ReceiptPrintService(_jsRuntime.Object, dateTimeZone, NullLogger<ReceiptPrintService>.Instance);
    }

    [Fact]
    public async Task PrintThermalAsync_StoreZoneBuenosAires_PayloadContainsLocalTimeNotUtc()
    {
        SetupPrintReceiptCapture();
        var sale = new SaleResponse { CreatedAt = UtcInstant };
        var store = new StoreDto { Id = StoreId, Name = "Arggon" };
        var service = CreateService(storeTimezone: "America/Argentina/Buenos_Aires");

        await service.PrintThermalAsync(sale, store);

        var payload = _printArgs![1]!;
        var date = (string)payload.GetType().GetProperty("date")!.GetValue(payload)!;
        Assert.Equal("2026-08-09 23:30", date);
    }

    [Fact]
    public async Task PrintThermalAsync_ZoneResolutionFails_FallsBackToUtcWallClock()
    {
        SetupBrowserTimeZone(null);
        SetupPrintReceiptCapture();
        var sale = new SaleResponse { CreatedAt = UtcInstant };
        var store = new StoreDto { Id = Guid.NewGuid(), Name = "Arggon" };
        var service = CreateService(storeTimezone: null);

        await service.PrintThermalAsync(sale, store);

        var payload = _printArgs![1]!;
        var date = (string)payload.GetType().GetProperty("date")!.GetValue(payload)!;
        Assert.Equal("2026-08-10 02:30", date);
    }

    [Fact]
    public async Task PrintThermalAsync_WebUsbUnsupported_ThrowsAndDoesNotPrint()
    {
        _module
            .Setup(m => m.InvokeAsync<bool>("isWebUsbSupported", It.IsAny<object?[]?>()))
            .ReturnsAsync(false);
        SetupPrintReceiptCapture();
        var sale = new SaleResponse { CreatedAt = UtcInstant };
        var store = new StoreDto { Id = StoreId, Name = "Arggon" };
        var service = CreateService(storeTimezone: "America/Argentina/Buenos_Aires");

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PrintThermalAsync(sale, store));
    }

    private object?[]? _printArgs;

    private void SetupPrintReceiptCapture()
    {
        _module
            .Setup(m => m.InvokeAsync<Microsoft.JSInterop.Infrastructure.IJSVoidResult>(
                "printReceipt", It.IsAny<object?[]?>()))
            .Callback((string _, object?[]? args) => _printArgs = args)
            .ReturnsAsync(Mock.Of<Microsoft.JSInterop.Infrastructure.IJSVoidResult>());
    }

    private void SetupBrowserTimeZone(string? timeZoneId)
    {
        _module
            .Setup(m => m.InvokeAsync<string?>("getTimeZone", It.IsAny<CancellationToken>(), It.IsAny<object?[]?>()))
            .ReturnsAsync(timeZoneId);
    }
}
