namespace ArggonStores.Application.Billing.Monotributo;





public static class MonotributoDefaults
{
    public const string ArtTimeZoneId = "America/Argentina/Buenos_Aires";


    public const string CapPeriodLabel = "2026-08";

    public const string RecategorizationCapLabel = "A " + CapPeriodLabel;
    public const string RegimeExitCapLabel = "K " + CapPeriodLabel;

    public const decimal RecategorizationCapArs = 12_009_410.45m;
    public const decimal RegimeExitCapArs = 126_610_838.75m;

    public const decimal WatchRatio = 0.70m;
    public const decimal UrgentRatio = 0.85m;






    public const decimal MeanMonthDays = 365.25m / 12m;
}
