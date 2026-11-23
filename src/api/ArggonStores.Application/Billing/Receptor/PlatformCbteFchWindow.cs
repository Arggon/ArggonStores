using ArggonStores.Application.Billing.Invoicing;

namespace ArggonStores.Application.Billing.Receptor;










public static class PlatformCbteFchWindow
{





    public const string ErrorOutsideCbteFchWindow = "OUTSIDE_CBTEFCH_WINDOW";

    public const int ServiceWindowDays = PlatformFacturaCBusinessDate.DefaultServiceWindowDays;
    public const int GoodsWindowDays = 5;
    public const int ConceptoProductos = 1;

    public static int DaysFor(int concepto) =>
        concepto == ConceptoProductos ? GoodsWindowDays : ServiceWindowDays;


    public static DateOnly ToIssueDate(DateTime hookCreatedAtUtc) =>
        PlatformFacturaCBusinessDate.ToArtDate(hookCreatedAtUtc);


    public static bool IsWithin(int concepto, DateTime hookCreatedAtUtc, DateTime utcNow) =>
        IsWithin(concepto, ToIssueDate(hookCreatedAtUtc), utcNow);


    public static bool IsWithin(int concepto, DateOnly cbteFch, DateTime utcNow) =>
        PlatformFacturaCBusinessDate.IsWithinServiceWindow(cbteFch, utcNow, DaysFor(concepto));






    public static DateOnly? ResolveIssueDate(
        DateTime hookCreatedAtUtc,
        DateOnly? lastAuthorizedCbteFch,
        DateTime utcNow,
        int concepto = PlatformFacturaCMoney.ConceptoServicios) =>
        ResolveIssueDate(ToIssueDate(hookCreatedAtUtc), lastAuthorizedCbteFch, utcNow, concepto);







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
