using ArggonStores.Domain.Enums;

namespace ArggonStores.Application.Billing.Monotributo;

/// <summary>
/// Pure inclusion / netting / annualization rules for the #974 rolling ingresos-brutos metric.
/// Keep in sync with <c>MonotributoRollingIngresoQuery</c>.
/// </summary>
public static class MonotributoRollingIngresoMath
{
    public static bool IncludeAuthorizedDocument(
        PlatformSubscriptionInvoiceStatus status,
        string? cae,
        DateOnly? cbteFch,
        DateOnly fromInclusiveArt,
        DateOnly toInclusiveArt)
    {
        if (status != PlatformSubscriptionInvoiceStatus.Authorized)
            return false;
        if (string.IsNullOrWhiteSpace(cae))
            return false;
        if (cbteFch is null)
            return false;
        return cbteFch.Value >= fromInclusiveArt && cbteFch.Value <= toInclusiveArt;
    }

    public static decimal NetIngresoBrutoArs(decimal facturaCSumArs, decimal notaCreditoCSumArs)
    {
        var net = decimal.Round(facturaCSumArs, 2, MidpointRounding.AwayFromZero)
                  - decimal.Round(notaCreditoCSumArs, 2, MidpointRounding.AwayFromZero);
        return net < 0m ? 0m : net;
    }

    /// <summary>
    /// Whole months from first authorized invoice ART date to evaluation ART date (min 1).
    /// first 2026-01-15 → eval 2026-01-20 = 1; → eval 2026-06-15 = 5; → eval 2027-01-15 = 12.
    /// </summary>
    public static int CountMonthsOfHistory(DateOnly firstInvoiceArt, DateOnly evaluationArt)
    {
        if (evaluationArt < firstInvoiceArt)
            throw new ArgumentException("Evaluation date cannot be before first invoice date.");

        var months = (evaluationArt.Year - firstInvoiceArt.Year) * 12
                     + (evaluationArt.Month - firstInvoiceArt.Month);
        if (evaluationArt.Day < firstInvoiceArt.Day)
            months--;
        return Math.Max(1, months);
    }

    public static decimal Annualize(decimal rollingSumArs, int monthsOfHistory)
    {
        var months = Math.Max(1, monthsOfHistory);
        var rolling = decimal.Round(rollingSumArs, 2, MidpointRounding.AwayFromZero);
        return decimal.Round(rolling * 12m / months, 2, MidpointRounding.AwayFromZero);
    }
}
