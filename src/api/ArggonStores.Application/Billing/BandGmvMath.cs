namespace ArggonStores.Application.Billing;

/// <summary>
/// Band GMV helpers (sales-bands-proposal §2.1–§2.2 / design-972 §2.6).
/// </summary>
public static class BandGmvMath
{
    /// <summary>
    /// Net POS contribution: Completed adds Total; Voided contributes 0 (full void = full exclusion).
    /// PendingSync and other statuses are ignored. POS has no partial-refund rows today.
    /// </summary>
    public static decimal NetPosSaleContribution(Domain.Enums.SaleStatus status, decimal total) =>
        status == Domain.Enums.SaleStatus.Completed ? total : 0m;

    /// <summary>
    /// §2.2: (sum over window / divisor) × 30. Divisor is <paramref name="windowDays"/> when the
    /// store has full window history; otherwise the available history days (design-972 short window).
    /// </summary>
    public static decimal To30DayEquivalent(
        decimal netGmvInWindowArs,
        int windowDays,
        int historyDays)
    {
        var window = Math.Max(1, windowDays);
        var divisor = Math.Clamp(historyDays, 1, window);
        return decimal.Round(netGmvInWindowArs / divisor * 30m, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// History days for the divisor: full <paramref name="windowDays"/> when the store existed at or
    /// before <paramref name="periodStartUtc"/>; otherwise days since store creation (capped).
    /// </summary>
    public static int ResolveHistoryDays(
        DateTime asOfUtc,
        DateTime periodStartUtc,
        DateTime? storeCreatedAtUtc,
        int windowDays)
    {
        var window = Math.Max(1, windowDays);
        if (storeCreatedAtUtc is null)
            return window;
        var created = storeCreatedAtUtc.Value.Kind == DateTimeKind.Utc
            ? storeCreatedAtUtc.Value
            : DateTime.SpecifyKind(storeCreatedAtUtc.Value.ToUniversalTime(), DateTimeKind.Utc);
        if (created <= periodStartUtc)
            return window;
        var days = (int)Math.Ceiling((asOfUtc - created).TotalDays);
        return Math.Clamp(Math.Max(1, days), 1, window);
    }

    public static bool AmountsMatch(decimal leftArs, decimal rightArs) =>
        decimal.Round(leftArs, 2, MidpointRounding.AwayFromZero)
        == decimal.Round(rightArs, 2, MidpointRounding.AwayFromZero);
}
