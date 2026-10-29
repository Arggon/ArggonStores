using ArggonStores.Domain.Legal;

namespace ArggonStores.Tests.Domain;

/// <summary>#1004 / #1003: acceptance evidence must stay outside the 90-day operational purge.</summary>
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
}
