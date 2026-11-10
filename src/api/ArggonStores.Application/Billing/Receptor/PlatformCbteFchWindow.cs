using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Application.Billing.Receptor;

/// <summary>
/// Concepto-aware <c>CbteFch</c> window (ARCA manual v4.8 <c>CbteFch</c>: Concepto 1 goods ±5 days,
/// Concepto 2/3 services ±10 days, around the generation date). Delegates to
/// <see cref="PlatformFacturaCBusinessDate"/> — the shared ART helper that also lands with
/// PR #1259 / #1260 (byte-identical file) — so the receptor re-queue and the worker gate use one rule.
/// Never mutates the date: callers refuse to issue outside the window (never backdate).
/// </summary>
public static class PlatformCbteFchWindow
{
    public const int ServiceWindowDays = PlatformFacturaCBusinessDate.DefaultServiceWindowDays;
    public const int GoodsWindowDays = 5;
    public const int ConceptoProductos = 1;

    public static int DaysFor(int concepto) =>
        concepto == ConceptoProductos ? GoodsWindowDays : ServiceWindowDays;

    /// <summary>True when the ART <c>CbteFch</c> of <paramref name="hookCreatedAtUtc"/> is inside the window today.</summary>
    public static bool IsWithin(int concepto, DateTime hookCreatedAtUtc, DateTime utcNow) =>
        PlatformFacturaCBusinessDate.IsWithinServiceWindow(
            PlatformFacturaCBusinessDate.ToArtDate(hookCreatedAtUtc),
            utcNow,
            DaysFor(concepto));
}
