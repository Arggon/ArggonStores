namespace ArggonStores.Application.Billing.Monotributo;

/// <summary>
/// Pure netting / annualization rules for the #974 rolling ingresos-brutos metric.
/// Inclusion filters (Authorized + CAE + CbteTipo 11/13 + Production issuer) live in
/// <c>MonotributoRollingIngresoQuery</c> (Postgres path) — no parallel copy here.
/// </summary>
public static class MonotributoRollingIngresoMath
{
    public static decimal NetIngresoBrutoArs(decimal facturaCSumArs, decimal notaCreditoCSumArs)
    {
        var net = decimal.Round(facturaCSumArs, 2, MidpointRounding.AwayFromZero)
                  - decimal.Round(notaCreditoCSumArs, 2, MidpointRounding.AwayFromZero);
        return net < 0m ? 0m : net;
    }

    /// <summary>
    /// Exact elapsed months between first authorized invoice ART date and evaluation ART date.
    /// <c>days / (365.25/12)</c>, clamped to a minimum of 1 so annualize never divides by zero.
    /// Choice (Finance #1255 nit): do <b>not</b> floor to whole months — that inflated the
    /// annualized pace (N+1 invoices / N months). Documented in the PR body.
    /// </summary>
    public static decimal CountMonthsOfHistory(DateOnly firstInvoiceArt, DateOnly evaluationArt)
    {
        if (evaluationArt < firstInvoiceArt)
            throw new ArgumentException("Evaluation date cannot be before first invoice date.");

        var days = evaluationArt.DayNumber - firstInvoiceArt.DayNumber;
        if (days <= 0)
            return 1m;

        var months = days / MonotributoDefaults.MeanMonthDays;
        return months < 1m ? 1m : months;
    }

    public static decimal Annualize(decimal rollingSumArs, decimal monthsOfHistory)
    {
        var months = monthsOfHistory < 1m ? 1m : monthsOfHistory;
        var rolling = decimal.Round(rollingSumArs, 2, MidpointRounding.AwayFromZero);
        return decimal.Round(rolling * 12m / months, 2, MidpointRounding.AwayFromZero);
    }
}
