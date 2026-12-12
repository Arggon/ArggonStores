using System.Globalization;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

public sealed class DateTimeZoneService : IDateTimeZoneService
{
    private static readonly TimeSpan ZoneCacheTtl = TimeSpan.FromMinutes(5);

    private readonly IAuthState _authState;
    private readonly IStoreSettingsService _storeSettings;
    private readonly IJSRuntime _jsRuntime;
    private readonly TimeProvider _timeProvider;

    private readonly Dictionary<Guid, (TimeZoneInfo Zone, DateTimeOffset CachedAt)> _zoneCache = new();
    private TimeZoneInfo _lastResolvedZone = TimeZoneInfo.Utc;
    private TimeZoneInfo? _browserZone;
    private Task<string?>? _browserZoneTask;
    private bool _browserZoneResolved;

    public DateTimeZoneService(IAuthState authState, IStoreSettingsService storeSettings, IJSRuntime jsRuntime, TimeProvider timeProvider)
    {
        _authState = authState;
        _storeSettings = storeSettings;
        _jsRuntime = jsRuntime;
        _timeProvider = timeProvider;
    }

    private Guid? CurrentStoreId => Guid.TryParse(_authState.StoreId, out var storeId) ? storeId : null;

    public async Task<TimeZoneInfo> GetTargetZoneAsync(CancellationToken ct = default)
    {
        var now = _timeProvider.GetUtcNow();
        var storeId = CurrentStoreId;
        if (storeId is Guid id && _zoneCache.TryGetValue(id, out var cached) && now - cached.CachedAt < ZoneCacheTtl)
        {
            _lastResolvedZone = cached.Zone;
            return cached.Zone;
        }

        var zone = await ResolveStoreZoneAsync(ct).ConfigureAwait(false)
                   ?? await ResolveBrowserZoneAsync(ct).ConfigureAwait(false)
                   ?? TimeZoneInfo.Utc;

        if (storeId is Guid key)
        {
            _zoneCache[key] = (zone, now);
        }
        _lastResolvedZone = zone;
        return zone;
    }

    public DateTimeOffset Convert(DateTimeOffset utc, TimeZoneInfo? zone = null)
        => TimeZoneInfo.ConvertTime(utc, zone ?? _lastResolvedZone);

    public string Format(DateTimeOffset utc, string? format = null, TimeZoneInfo? zone = null)
        => Convert(utc, zone).ToString(format ?? DateTimeFormats.ListDateTime, CultureInfo.InvariantCulture);

    private async Task<TimeZoneInfo?> ResolveStoreZoneAsync(CancellationToken ct)
    {
        try
        {
            var settings = await _storeSettings.GetSettingsAsync(ct).ConfigureAwait(false);
            var timezone = settings.Data?.Timezone;
            return string.IsNullOrWhiteSpace(timezone) ? null : TryFindZone(timezone!);
        }
        catch
        {
            return null;
        }
    }

    private async Task<TimeZoneInfo?> ResolveBrowserZoneAsync(CancellationToken ct)
    {
        if (!_browserZoneResolved)
        {
            _browserZoneTask ??= GetBrowserTimeZoneFromJsAsync();
            var id = await _browserZoneTask.WaitAsync(ct).ConfigureAwait(false);
            _browserZone = string.IsNullOrWhiteSpace(id) ? null : TryFindZone(id!);
            _browserZoneResolved = true;
        }

        return _browserZone;
    }

    private async Task<string?> GetBrowserTimeZoneFromJsAsync()
    {
        try
        {
            var module = await _jsRuntime.InvokeAsync<IJSObjectReference>(
                "import", "js/date-time.js").ConfigureAwait(false);
            try
            {
                return await module.InvokeAsync<string?>("getTimeZone", CancellationToken.None)
                    .ConfigureAwait(false);
            }
            finally
            {
                await module.DisposeAsync().ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException)
        {
            return null;
        }
    }

    private static TimeZoneInfo? TryFindZone(string ianaId)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(ianaId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return null;
        }
    }
}
