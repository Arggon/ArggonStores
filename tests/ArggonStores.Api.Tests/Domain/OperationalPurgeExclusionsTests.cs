using ArggonStores.Domain.Legal;

namespace ArggonStores.Tests.Domain;

/// <summary>#1004 / #1003 / #745 B2: legal evidence must stay outside the 90-day operational purge.</summary>
public class OperationalPurgeExclusionsTests
{
    [Fact]
    public void LegalEvidenceTables_IncludeAcceptancesAndDocuments()
    {
        Assert.Contains("MerchantAgreementAcceptances", OperationalPurgeExclusions.LegalEvidenceTables);
        Assert.Contains("MerchantAgreementDocuments", OperationalPurgeExclusions.LegalEvidenceTables);
        Assert.True(OperationalPurgeExclusions.IsExcluded("MerchantAgreementAcceptances"));
        Assert.True(OperationalPurgeExclusions.IsExcluded("MerchantAgreementDocuments"));
        Assert.False(OperationalPurgeExclusions.IsExcluded("Products"));
    }

    [Fact]
    public void LegalEvidenceTables_IncludeConstanciaAndCancellationRequests()
    {
        Assert.Contains("SubscriptionConstancias", OperationalPurgeExclusions.LegalEvidenceTables);
        Assert.Contains("SubscriptionCancellationRequests", OperationalPurgeExclusions.LegalEvidenceTables);
        Assert.Contains("SubscriptionConstanciaRetentionEvents", OperationalPurgeExclusions.LegalEvidenceTables);
        Assert.True(OperationalPurgeExclusions.IsExcluded("SubscriptionConstancias"));
        Assert.True(OperationalPurgeExclusions.IsExcluded("SubscriptionCancellationRequests"));
        Assert.True(OperationalPurgeExclusions.IsExcluded("SubscriptionConstanciaRetentionEvents"));
        // Architecture: do not string-match FiscalArchive* here — archive tables use a separate allowlist.
        Assert.DoesNotContain(
            OperationalPurgeExclusions.LegalEvidenceTables,
            t => t.Contains("FiscalArchive", StringComparison.Ordinal));
    }
}
