namespace ArggonStores.Application.Billing.Invoicing;















public static class PlatformInvoiceParkCodes
{
    public const string DataKind = "data";
    public const string OpsKind = "ops";


    public static bool IsDataPark(string? code) =>
        string.Equals(code, PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, StringComparison.Ordinal);


    public static string KindOf(string? code) => IsDataPark(code) ? DataKind : OpsKind;
}
