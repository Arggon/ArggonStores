namespace ArggonStores.Web.Tests.Services;

using Microsoft.Extensions.Time.Testing;

public class DateTimeZoneServiceTest
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly DateTimeOffset UtcInstant = new(2026, 8, 10, 2, 30, 0, TimeSpan.Zero);

    private readonly Mock<IApiClient> _apiClient = new();
    private readonly Mock<IQueryCacheService> _queryCache = new();
    private readonly Mock<IAuthState> _authState = new();
    private readonly Mock<IJSRuntime> _jsRuntime = new();
    private readonly Mock<IJSObjectReference> _module = new();

    public DateTimeZoneServiceTest()
    {
        _authState.Setup(a => a.StoreId).Returns(StoreId.ToString());
        _jsRuntime
            .Setup(r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]>()))
            .ReturnsAsync(_module.Object);
    }

    private DateTimeZoneService CreateService(
        string? storeTimezone = null,
        string? timezoneAfterExpiry = null,
        TimeProvider? timeProvider = null)
    {
        if (timezoneAfterExpiry is null)
        {
            _queryCache
                .Setup(c => c.GetOrFetchAsync<StoreSettingsDto>(
                    It.IsAny<string>(),
                    It.IsAny<Func<Task<StoreSettingsDto>>>(),
                    It.IsAny<QueryOptions?>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(new QueryResult<StoreSettingsDto>(
                    new StoreSettingsDto { Timezone = storeTimezone }, false, false, null));
        }
        else
        {
            _queryCache
                .SetupSequence(c => c.GetOrFetchAsync<StoreSettingsDto>(
                    It.IsAny<string>(),
                    It.IsAny<Func<Task<StoreSettingsDto>>>(),
                    It.IsAny<QueryOptions?>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(new QueryResult<StoreSettingsDto>(
                    new StoreSettingsDto { Timezone = storeTimezone }, false, false, null))
                .ReturnsAsync(new QueryResult<StoreSettingsDto>(
                    new StoreSettingsDto { Timezone = timezoneAfterExpiry }, false, false, null));
        }

        return new DateTimeZoneService(
            _authState.Object,
            new StoreSettingsService(_apiClient.Object, _queryCache.Object, _authState.Object),
            _jsRuntime.Object,
            timeProvider ?? TimeProvider.System);
    }

    private void SetupBrowserTimeZone(string? timeZoneId)
    {
        _module
            .Setup(m => m.InvokeAsync<string?>("getTimeZone", It.IsAny<CancellationToken>(), It.IsAny<object?[]?>()))
            .ReturnsAsync(timeZoneId);
    }

    [Fact]
    public async Task GetTargetZoneAsync_StoreSettingConfigured_ReturnsStoreZone()
    {
        var service = CreateService(storeTimezone: "America/Argentina/Buenos_Aires");

        var zone = await service.GetTargetZoneAsync();

        Assert.Equal("America/Argentina/Buenos_Aires", zone.Id);
    }

    [Fact]
    public async Task GetTargetZoneAsync_NoStoreSetting_UsesBrowserDetectedZone()
    {
        SetupBrowserTimeZone("Europe/Madrid");
        var service = CreateService(storeTimezone: null);

        var zone = await service.GetTargetZoneAsync();

        Assert.Equal("Europe/Madrid", zone.Id);
    }

    [Fact]
    public async Task GetTargetZoneAsync_NoStoreSettingAndJsReturnsNull_FallsBackToUtc()
    {
        SetupBrowserTimeZone(null);
        var service = CreateService(storeTimezone: null);

        var zone = await service.GetTargetZoneAsync();

        Assert.Equal(TimeZoneInfo.Utc.Id, zone.Id);
    }

    [Fact]
    public async Task GetTargetZoneAsync_NoStoreSettingAndJsInteropThrows_FallsBackToUtc()
    {
        _module
            .Setup(m => m.InvokeAsync<string?>("getTimeZone", It.IsAny<CancellationToken>(), It.IsAny<object?[]?>()))
            .ThrowsAsync(new JSException("Intl not supported"));
        var service = CreateService(storeTimezone: null);

        var exception = await Record.ExceptionAsync(() => service.GetTargetZoneAsync());

        Assert.Null(exception);
        var zone = await service.GetTargetZoneAsync();
        Assert.Equal(TimeZoneInfo.Utc.Id, zone.Id);
    }

    [Fact]
    public async Task GetTargetZoneAsync_StoreSettingsLookupThrows_ReturnsBrowserZone()
    {
        SetupBrowserTimeZone("Europe/Madrid");
        _queryCache
            .Setup(c => c.GetOrFetchAsync<StoreSettingsDto>(
                It.IsAny<string>(),
                It.IsAny<Func<Task<StoreSettingsDto>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("store settings lookup failed"));
        var service = new DateTimeZoneService(
            _authState.Object,
            new StoreSettingsService(_apiClient.Object, _queryCache.Object, _authState.Object),
            _jsRuntime.Object,
            TimeProvider.System);

        var zone = await service.GetTargetZoneAsync();

        Assert.Equal("Europe/Madrid", zone.Id);
    }

    [Fact]
    public async Task GetTargetZoneAsync_InvalidIanaStoreSetting_FallsBackToBrowserZone()
    {
        SetupBrowserTimeZone("America/Sao_Paulo");
        var service = CreateService(storeTimezone: "Not/A_Real_Zone");

        var zone = await service.GetTargetZoneAsync();

        Assert.Equal("America/Sao_Paulo", zone.Id);
    }

    [Fact]
    public async Task GetTargetZoneAsync_StoreSettingTakesPrecedenceOverBrowserZone()
    {
        SetupBrowserTimeZone("Europe/Madrid");
        var service = CreateService(storeTimezone: "America/Argentina/Buenos_Aires");

        var zone = await service.GetTargetZoneAsync();

        Assert.Equal("America/Argentina/Buenos_Aires", zone.Id);
    }

    [Fact]
    public async Task GetTargetZoneAsync_SecondCallWithinTtl_IsServedFromCacheWithoutNewLookups()
    {
        var timeProvider = new FakeTimeProvider();
        SetupBrowserTimeZone("Europe/Madrid");
        var service = CreateService(storeTimezone: null, timeProvider: timeProvider);

        await service.GetTargetZoneAsync();
        timeProvider.Advance(TimeSpan.FromMinutes(4));
        await service.GetTargetZoneAsync();

        _queryCache.Verify(
            c => c.GetOrFetchAsync<StoreSettingsDto>(
                It.IsAny<string>(),
                It.IsAny<Func<Task<StoreSettingsDto>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
        _jsRuntime.Verify(
            r => r.InvokeAsync<IJSObjectReference>("import", It.IsAny<object?[]?>()),
            Times.Once);
    }

    [Fact]
    public async Task GetTargetZoneAsync_AfterTtlExpiry_ReResolvesChangedStoreSetting()
    {
        var timeProvider = new FakeTimeProvider();
        var service = CreateService(
            storeTimezone: "America/Argentina/Buenos_Aires",
            timezoneAfterExpiry: "Europe/Madrid",
            timeProvider: timeProvider);

        await service.GetTargetZoneAsync();
        timeProvider.Advance(TimeSpan.FromMinutes(5));
        var zone = await service.GetTargetZoneAsync();

        Assert.Equal("Europe/Madrid", zone.Id);
        _queryCache.Verify(
            c => c.GetOrFetchAsync<StoreSettingsDto>(
                It.IsAny<string>(),
                It.IsAny<Func<Task<StoreSettingsDto>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public async Task Convert_StoreZoneUtcMinusThree_ShiftsFixedInstantByOffset()
    {
        var service = CreateService(storeTimezone: "America/Argentina/Buenos_Aires");
        var zone = await service.GetTargetZoneAsync();

        var converted = service.Convert(UtcInstant, zone);

        Assert.Equal(TimeSpan.FromHours(-3), converted.Offset);
        Assert.Equal(new DateTimeOffset(2026, 8, 9, 23, 30, 0, TimeSpan.FromHours(-3)), converted);
    }

    [Fact]
    public async Task Format_DefaultPattern_RendersListDateTimeInTargetZone()
    {
        var service = CreateService(storeTimezone: "America/Argentina/Buenos_Aires");
        await service.GetTargetZoneAsync();

        var formatted = service.Format(UtcInstant);

        Assert.Equal("09/08/2026 23:30", formatted);
    }

    [Fact]
    public async Task Format_TimeOnlyPattern_RendersLocalClockTimeOnly()
    {
        var service = CreateService(storeTimezone: "America/Argentina/Buenos_Aires");
        await service.GetTargetZoneAsync();

        var formatted = service.Format(UtcInstant, DateTimeFormats.TimeOnly);

        Assert.Equal("23:30", formatted);
    }

    [Fact]
    public async Task Format_UtcFallback_RendersUtcWallClock()
    {
        SetupBrowserTimeZone(null);
        var service = CreateService(storeTimezone: null);
        await service.GetTargetZoneAsync();

        var formatted = service.Format(UtcInstant, DateTimeFormats.DateOnly);

        Assert.Equal("10/08/2026", formatted);
    }

    [Fact]
    public async Task Format_BrowserZoneFallback_ConvertsToBrowserOffset()
    {
        SetupBrowserTimeZone("Europe/Madrid");
        var service = CreateService(storeTimezone: null);
        await service.GetTargetZoneAsync();

        var formatted = service.Format(UtcInstant);

        Assert.Equal("10/08/2026 04:30", formatted);
    }

    [Fact]
    public void Format_ExplicitZoneParameter_DoesNotRequirePriorResolution()
    {
        var service = CreateService();
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

        Assert.Equal("23:30", service.Format(UtcInstant, DateTimeFormats.TimeOnly, zone));
    }
}
