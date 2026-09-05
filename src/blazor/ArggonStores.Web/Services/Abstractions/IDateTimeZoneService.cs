namespace ArggonStores.Web.Services.Abstractions;

/// <summary>
/// Centralized display-format patterns for date/time rendering, replacing the
/// per-component format strings that existed across pages and components.
/// </summary>
/// <remarks>
/// Mapping to former call sites:
/// <list type="bullet">
/// <item><see cref="ListDateTime"/> — sales/order/stock-movement list rows and detail views
/// (<c>SalesHistory</c> raw <c>ToString()</c>, <c>CashShifts</c>/<c>CashReconciliation</c> "dd/MM/yyyy HH:mm").</item>
/// <item><see cref="TimeOnly"/> — compact sidebars and shift headers
/// (<c>PendingOrdersSidebar.FormatTime</c>, <c>Checkout</c>, <c>CloseShiftScreen</c>,
/// <c>ShiftReportModal</c> "HH:mm").</item>
/// <item><see cref="DateOnly"/> — date-only labels (<c>ShiftReportModal</c> "dd/MM/yyyy").</item>
/// <item><see cref="General"/> — dashboard tables that previously used "g"
/// (<c>Dashboard</c> stock movements, <c>StoreSettings</c> MercadoPago timestamp).</item>
/// </list>
/// </remarks>
public static class DateTimeFormats
{
    /// <summary>"dd/MM/yyyy HH:mm" — default pattern for list rows and detail views.</summary>
    public const string ListDateTime = "dd/MM/yyyy HH:mm";
    /// <summary>"HH:mm" — compact time-only displays (sidebars, open/close headers).</summary>
    public const string TimeOnly = "HH:mm";
    /// <summary>"dd/MM/yyyy" — calendar-day-only displays (shift report header).</summary>
    public const string DateOnly = "dd/MM/yyyy";
    /// <summary>"g" — general short date+time previously used by Dashboard tables.</summary>
    public const string General = "g";
    /// <summary>"yyyy-MM-dd HH:mm" — machine-readable-ish layout for thermal receipt payloads
    /// (unambiguous, fixed-width, locale-independent; rendered verbatim by
    /// <c>wwwroot/js/receipt-print.js</c>).</summary>
    public const string ReceiptDateTime = "yyyy-MM-dd HH:mm";
}

/// <summary>
/// Converts UTC timestamps to the store's configured IANA timezone for display,
/// following the fallback chain: store setting → browser-detected → UTC.
/// </summary>
public interface IDateTimeZoneService
{
    /// <summary>
    /// Resolves the target display timezone for a store, applying the fallback
    /// chain: store setting → browser-detected → UTC. The result is cached per
    /// store for the lifetime of this service instance.
    /// </summary>
    Task<TimeZoneInfo> GetTargetZoneAsync(Guid storeId, CancellationToken ct = default);
    /// <summary>
    /// Converts a UTC instant to the given zone; when <paramref name="zone"/> is
    /// omitted, uses the zone last resolved by <see cref="GetTargetZoneAsync"/>
    /// (UTC before the first resolution).
    /// </summary>
    DateTimeOffset Convert(DateTimeOffset utc, TimeZoneInfo? zone = null);
    /// <summary>
    /// Formats a UTC instant in the target timezone using the given pattern;
    /// defaults to <see cref="DateTimeFormats.ListDateTime"/>.
    /// </summary>
    string Format(DateTimeOffset utc, string? format = null, TimeZoneInfo? zone = null);
}
