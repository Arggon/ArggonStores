using System.Globalization;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.JSInterop;

namespace ArggonStores.Web.Services;

/// <summary>
/// Default <see cref="IDateTimeZoneService"/>: resolves the display timezone via
/// store setting → browser-detected → UTC, caching the resolved zone per store
/// with a 5-minute TTL (aligned with the settings cache staleness budget) and
/// detecting the browser zone once via JS interop.
/// </summary>
public sealed class DateTimeZoneService : IDateTimeZoneService
{
    private static readonly TimeSpan ZoneCacheTtl = TimeSpan.FromMinutes(5);

    private readonly IStoreSettingsService _storeSettings;
    private readonly IJSRuntime _jsRuntime;
    private readonly TimeProvider _timeProvider;

    private readonly Dictionary<Guid, (TimeZoneInfo Zone, DateTimeOffset CachedAt)> _zoneCache = new();
    private TimeZoneInfo _lastResolvedZone = TimeZoneInfo.Utc;
    private TimeZoneInfo? _browserZone;
    private Task<string?>? _browserZoneTask;
    private bool _browserZoneResolved;

    public DateTimeZoneService(IStoreSettingsService storeSettings, IJSRuntime jsRuntime, TimeProvider timeProvider)
    {
        _storeSettings = storeSettings;
        _jsRuntime = jsRuntime;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public async Task<TimeZoneInfo> GetTargetZoneAsync(Guid storeId, CancellationToken ct = default)
    {
        var now = _timeProvider.GetUtcNow();
        if (_zoneCache.TryGetValue(storeId, out var cached) && now - cached.CachedAt < ZoneCacheTtl)
        {
            _lastResolvedZone = cached.Zone;
            return cached.Zone;
        }

        var zone = await ResolveStoreZoneAsync(storeId, ct).ConfigureAwait(false)
                   ?? await ResolveBrowserZoneAsync(ct).ConfigureAwait(false)
                   ?? TimeZoneInfo.Utc;

        _zoneCache[storeId] = (zone, now);
        _lastResolvedZone = zone;
        return zone;
    }

    /// <inheritdoc />
    public DateTimeOffset Convert(DateTimeOffset utc, TimeZoneInfo? zone = null)
        => TimeZoneInfo.ConvertTime(utc, zone ?? _lastResolvedZone);

    /// <inheritdoc />
    public string Format(DateTimeOffset utc, string? format = null, TimeZoneInfo? zone = null)
        => Convert(utc, zone).ToString(format ?? DateTimeFormats.ListDateTime, CultureInfo.InvariantCulture);

    private async Task<TimeZoneInfo?> ResolveStoreZoneAsync(Guid storeId, CancellationToken ct)
    {
        try
        {
            var settings = await _storeSettings.GetSettingsAsync(ct).ConfigureAwait(false);
            var timezone = settings.Data?.Timezone;
            return string.IsNullOrWhiteSpace(timezone) ? null : TryFindZone(timezone!);
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException or TaskCanceledException)
        {
            // Settings unavailable (no store session, API error): fall silently to the next link.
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
            // Old browsers or prerendered contexts without Intl support: fall back to UTC.
            return null;
        }
    }

    private static TimeZoneInfo? TryFindZone(string ianaId)
    {
        try
        {
            // WASM runs ICU: only IANA identifiers resolve here (design D3).
            return TimeZoneInfo.FindSystemTimeZoneById(ianaId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return null;
        }
    }
}
