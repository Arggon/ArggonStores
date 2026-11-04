namespace ArggonStores.Domain.Legal;

/// <summary>
/// Tables the 90-day operational purge (#1003) must never delete or anonymize.
/// Acceptance evidence is kept until 5 years after the commercial relationship ends
/// (Legal provisional / CCyC art. 2560; lawyer to confirm), then destroyed under an
/// audited process — not by the operational purge job.
/// Constancia / cancel-request legal evidence (#745 B2 retention): same exclusion;
/// long-retention destruction must honor RetainUntil + LegalHold (fail closed).
/// </summary>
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

    public static bool IsExcluded(string tableName) =>
        LegalEvidenceTables.Contains(tableName, StringComparer.Ordinal);
}
