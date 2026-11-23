namespace ArggonStores.Application.Billing.Monotributo;






public static class MonotributoRollingIngresoMath
{
    public static decimal NetIngresoBrutoArs(decimal facturaCSumArs, decimal notaCreditoCSumArs)
    {
        var net = decimal.Round(facturaCSumArs, 2, MidpointRounding.AwayFromZero)
                  - decimal.Round(notaCreditoCSumArs, 2, MidpointRounding.AwayFromZero);
        return net < 0m ? 0m : net;
    }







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
