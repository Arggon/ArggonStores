namespace ArggonStores.Application.Billing.Monotributo;

/// <summary>
/// Single source for #974 monotributo tripwire defaults (labels, ART zone, caps).
/// Keep BillingOptions / appsettings / evaluator in sync with these constants.
/// </summary>
public static class MonotributoDefaults
{
    public const string ArtTimeZoneId = "America/Argentina/Buenos_Aires";

    /// <summary>ARCA table application month for the default caps (valores desde 1/08/2026).</summary>
    public const string CapPeriodLabel = "2026-08";

    public const string RecategorizationCapLabel = "A " + CapPeriodLabel;
    public const string RegimeExitCapLabel = "K " + CapPeriodLabel;

    public const decimal RecategorizationCapArs = 12_009_410.45m;
    public const decimal RegimeExitCapArs = 126_610_838.75m;

    public const decimal WatchRatio = 0.70m;
    public const decimal UrgentRatio = 0.85m;

    /// <summary>
    /// Mean Gregorian month length in days (365.25 / 12). Used as the exact-fraction
    /// divisor for annualized pace so whole-month flooring cannot inflate the pace
    /// (Finance nit on #1255).
    /// </summary>
    public const decimal MeanMonthDays = 365.25m / 12m;
}
