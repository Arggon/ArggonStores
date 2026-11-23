namespace ArggonStores.Domain.Legal;











public static class OperationalPurgeExclusions
{
    public static readonly IReadOnlyList<string> LegalEvidenceTables =
    [
        "MerchantAgreementAcceptances",
        "MerchantAgreementDocuments",
        "SubscriptionConstancias",
        "SubscriptionCancellationRequests",
        "SubscriptionConstanciaRetentionEvents",
    ];


    public static readonly IReadOnlyList<string> FiscalArchiveTables =
    [
        "PlatformSubscriptionInvoices",
        "PlatformSubscriptionCreditNotes",
        "PlatformSubscriptionInvoiceAttempts",
        "PlatformSubscriptionCreditNoteAttempts",


    ];

    public static bool IsExcluded(string tableName) =>
        LegalEvidenceTables.Contains(tableName, StringComparer.Ordinal)
        || FiscalArchiveTables.Contains(tableName, StringComparer.Ordinal);
}
