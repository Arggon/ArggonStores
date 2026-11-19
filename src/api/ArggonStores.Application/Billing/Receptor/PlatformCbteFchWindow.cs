using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Application.Billing.Receptor;

/// <summary>
/// Single CbteFch window implementation (ARCA manual v4.8: Concepto 1 goods ±5 days,
/// Concepto 2/3 services ±10 days, around the ART generation date). Delegates to
/// <see cref="PlatformFacturaCBusinessDate"/> — the shared ART helper that also lands with
/// PR #1259 / #1260 (byte-identical file). Receptor promotion, auto-issue, and (when #1260
/// merges) the worker SLA gate all call this type so there is one rule and one
/// <see cref="ErrorOutsideCbteFchWindow"/> marker. Never mutates the date: callers refuse
/// to issue outside the window (never backdate).
/// </summary>
public static class PlatformCbteFchWindow
{
    /// <summary>
    /// Manual-review / park marker when the resolved <c>CbteFch</c> is outside the official
    /// window. Same string #1260 used on <c>PlatformSubscriptionInvoiceProcessor</c>; that PR
    /// should switch to this constant when it merges <c>dev</c>.
    /// </summary>
    public const string ErrorOutsideCbteFchWindow = "OUTSIDE_CBTEFCH_WINDOW";

    public const int ServiceWindowDays = PlatformFacturaCBusinessDate.DefaultServiceWindowDays;
    public const int GoodsWindowDays = 5;
    public const int ConceptoProductos = 1;

    public static int DaysFor(int concepto) =>
        concepto == ConceptoProductos ? GoodsWindowDays : ServiceWindowDays;

    /// <summary>ART calendar date used as the invoice <c>CbteFch</c> for a hook's <c>CreatedAt</c>.</summary>
    public static DateOnly ToIssueDate(DateTime hookCreatedAtUtc) =>
        PlatformFacturaCBusinessDate.ToArtDate(hookCreatedAtUtc);

    /// <summary>True when the ART <c>CbteFch</c> of <paramref name="hookCreatedAtUtc"/> is inside the window today.</summary>
    public static bool IsWithin(int concepto, DateTime hookCreatedAtUtc, DateTime utcNow) =>
        IsWithin(concepto, ToIssueDate(hookCreatedAtUtc), utcNow);

    /// <summary>True when <paramref name="cbteFch"/> (already an ART business date) is inside the window today.</summary>
    public static bool IsWithin(int concepto, DateOnly cbteFch, DateTime utcNow) =>
        PlatformFacturaCBusinessDate.IsWithinServiceWindow(cbteFch, utcNow, DaysFor(concepto));

    /// <summary>
    /// AFIP error 10016: <c>CbteFch</c> must be on or after the last authorized date for the
    /// same PtoVta and CbteTipo. Returns <c>max(ART hook date, last authorized date)</c> when
    /// that value is inside the window; otherwise null (caller parks for manual review, no ARCA call).
    /// </summary>
    public static DateOnly? ResolveIssueDate(
        DateTime hookCreatedAtUtc,
        DateOnly? lastAuthorizedCbteFch,
        DateTime utcNow,
        int concepto = PlatformFacturaCMoney.ConceptoServicios) =>
        ResolveIssueDate(ToIssueDate(hookCreatedAtUtc), lastAuthorizedCbteFch, utcNow, concepto);

    /// <summary>
    /// Same rule as <see cref="ResolveIssueDate(DateTime, DateOnly?, DateTime, int)"/> with an
    /// explicit ART business date basis (<paramref name="hookBasisDate"/>) instead of deriving it
    /// from <c>CreatedAt</c>. The #1266 audited ops re-date passes its validated override here, so
    /// the window and 10016 rules stay single-sourced; it never backdates on its own.
    /// </summary>
    public static DateOnly? ResolveIssueDate(
        DateOnly hookBasisDate,
        DateOnly? lastAuthorizedCbteFch,
        DateTime utcNow,
        int concepto = PlatformFacturaCMoney.ConceptoServicios)
    {
        var candidate = lastAuthorizedCbteFch is { } last && last > hookBasisDate ? last : hookBasisDate;
        return IsWithin(concepto, candidate, utcNow) ? candidate : null;
    }
}
