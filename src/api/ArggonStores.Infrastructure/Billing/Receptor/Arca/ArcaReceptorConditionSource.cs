using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Shared.Billing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Billing.Receptor.Arca;

/// <summary>
/// Live <see cref="IReceptorConditionSource"/> backed by
/// <c>FEParamGetCondicionIvaReceptor(ClaseCmp="C")</c> (task-1266, Q1 option (b)).
/// <para>
/// Implements the seam contract exactly:
/// <list type="bullet">
/// <item>A fresh successful answer is served for <see cref="ArcaReceptorOptions.CacheTtlSeconds"/>.</item>
/// <item>After a failed call the <b>last good answer</b> is served with <c>Source = "cache"</c>,
/// up to <see cref="ArcaReceptorOptions.StaleRetentionSeconds"/>.</item>
/// <item>With no answer and no cache the result is
/// <see cref="ReceptorConditionSourceResult.Unavailable"/> (the catalog then leads to 503).</item>
/// </list>
/// IDs always come from ARCA and are never fabricated; unmapped descriptions are dropped (AC-23).
/// </para>
/// </summary>
public sealed class ArcaReceptorConditionSource : IReceptorConditionSource
{
    public const string SourceName = "arca";
    public const string CacheSourceName = "cache";

    private readonly IArcaFeParamClient _client;
    private readonly IOptionsMonitor<ArcaReceptorOptions> _options;
    private readonly TimeProvider _time;
    private readonly ILogger<ArcaReceptorConditionSource> _logger;

    private readonly object _gate = new();
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private CachedAnswer? _lastGood;
    private DateTimeOffset? _retryAfter;

    public ArcaReceptorConditionSource(
        IArcaFeParamClient client,
        IOptionsMonitor<ArcaReceptorOptions> options,
        TimeProvider time,
        ILogger<ArcaReceptorConditionSource> logger)
    {
        _client = client;
        _options = options;
        _time = time;
        _logger = logger;
    }

    public async Task<ReceptorConditionSourceResult> GetConditionsAsync(
        CancellationToken cancellationToken = default)
    {
        var options = _options.CurrentValue;
        var now = _time.GetUtcNow();

        lock (_gate)
        {
            if (_lastGood is { } fresh && now < fresh.FreshUntil)
                return Available(fresh.Entries, SourceName);
            if (_retryAfter is { } retryAfter && now < retryAfter)
                return Fallback("waiting for the failure backoff window", options);
        }

        await _refreshLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            now = _time.GetUtcNow();
            lock (_gate)
            {
                // Another request may have refreshed while this one waited.
                if (_lastGood is { } fresh && now < fresh.FreshUntil)
                    return Available(fresh.Entries, SourceName);
                if (_retryAfter is { } retryAfter && now < retryAfter)
                    return Fallback("waiting for the failure backoff window", options);
            }

            return await RefreshAsync(options, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private async Task<ReceptorConditionSourceResult> RefreshAsync(
        ArcaReceptorOptions options,
        CancellationToken cancellationToken)
    {
        try
        {
            var rows = await _client.GetCondicionIvaReceptorAsync(cancellationToken).ConfigureAwait(false);
            var entries = MapRows(rows, options, _logger);
            if (entries.Count == 0)
            {
                // A successful call with nothing usable (all rows unmapped or malformed) is not a
                // usable answer: it must not be cached as fresh, and the catalog stays fail-closed.
                return MarkFailureAndFallback("ARCA returned no mapped receptor conditions", options);
            }

            var now = _time.GetUtcNow();
            var freshUntil = now + TimeSpan.FromSeconds(Math.Max(1, options.CacheTtlSeconds));
            lock (_gate)
            {
                _lastGood = new CachedAnswer(entries, now, freshUntil);
                _retryAfter = null;
            }

            return Available(entries, SourceName);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Fail closed, never fabricate: sanitized message (the exception itself never carries
            // Token/Sign) + last-good cache when it is still within the retention window.
            _logger.LogWarning(ex, "ARCA receptor-condition refresh failed; the last good answer or a 503 will be served");
            return MarkFailureAndFallback("ARCA call failed", options);
        }
    }

    private ReceptorConditionSourceResult MarkFailureAndFallback(string reason, ArcaReceptorOptions options)
    {
        var now = _time.GetUtcNow();
        var backoff = TimeSpan.FromSeconds(Math.Clamp(options.FailureBackoffSeconds, 0, 600));
        lock (_gate)
        {
            _retryAfter = backoff > TimeSpan.Zero ? now + backoff : null;
        }
        return Fallback(reason, options);
    }

    private ReceptorConditionSourceResult Fallback(string reason, ArcaReceptorOptions options)
    {
        var now = _time.GetUtcNow();
        lock (_gate)
        {
            if (_lastGood is { } cached)
            {
                var retention = TimeSpan.FromSeconds(Math.Max(0, options.StaleRetentionSeconds));
                if (now - cached.FetchedAt <= retention)
                {
                    _logger.LogWarning(
                        "Serving the last good ARCA receptor-condition answer from cache ({Reason}); age {Age}",
                        reason,
                        now - cached.FetchedAt);
                    return Available(cached.Entries, CacheSourceName);
                }
            }
        }

        _logger.LogWarning(
            "ARCA receptor conditions are unavailable ({Reason}); no usable cache — the catalog fails closed (503)",
            reason);
        return ReceptorConditionSourceResult.Unavailable;
    }

    /// <summary>
    /// ARCA rows → internal keys through the explicit official-ID table. Rows from another
    /// <c>Cmp_Clase</c> when present and unmapped IDs are dropped (AC-23);
    /// duplicate keys keep the first row; malformed/absent IDs never produce an entry.
    /// </summary>
    internal static IReadOnlyList<ReceptorConditionSourceEntry> MapRows(
        IReadOnlyList<ArcaCondicionIvaReceptorRow> rows,
        ArcaReceptorOptions options,
        ILogger? logger)
    {
        var rules = ArcaConditionMapping.EffectiveRules(options);
        var entries = new List<ReceptorConditionSourceEntry>(rows.Count);
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (row.Id <= 0)
                continue;
            if (!string.IsNullOrWhiteSpace(row.CmpClase) && !IsClaseC(row.CmpClase))
            {
                logger?.LogDebug(
                    "Dropping ARCA receptor-condition row Id {RowId} with Cmp_Clase {CmpClase} (only C is offered)",
                    row.Id,
                    row.CmpClase);
                continue;
            }

            var key = ArcaConditionMapping.ResolveKey(row.Id, rules);
            if (key is null || !ReceptorDocRules.IsKnownKey(key))
            {
                logger?.LogDebug(
                    "Dropping unmapped ARCA receptor-condition row Id {RowId} '{Description}' (AC-23)",
                    row.Id,
                    row.Description);
                continue;
            }

            if (!seenKeys.Add(key))
            {
                logger?.LogWarning(
                    "ARCA returned more than one receptor-condition row for key {Key}; keeping the first",
                    key);
                continue;
            }

            entries.Add(new ReceptorConditionSourceEntry(key, row.Id, row.Description));
        }

        return entries;
    }

    /// <summary>
    /// True when a row applies to comprobante class C. ARCA may return the exact value <c>C</c>;
    /// if a response ever combines classes (for example <c>A/M/C</c>), C is accepted as one of the
    /// tokens. An absent value is accepted upstream (we requested <c>ClaseCmp=C</c>).
    /// </summary>
    internal static bool IsClaseC(string cmpClase) =>
        cmpClase
            .Split(['/', ',', ';', '|', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(token => string.Equals(token, "C", StringComparison.OrdinalIgnoreCase));

    private static ReceptorConditionSourceResult Available(
        IReadOnlyList<ReceptorConditionSourceEntry> entries,
        string source) =>
        new(true, source, entries);

    private sealed record CachedAnswer(
        IReadOnlyList<ReceptorConditionSourceEntry> Entries,
        DateTimeOffset FetchedAt,
        DateTimeOffset FreshUntil);
}
