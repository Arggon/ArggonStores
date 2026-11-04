using ArggonStores.Domain.Legal;

namespace ArggonStores.Tests.Domain;

/// <summary>#1004 / #1003 / #974: acceptance + fiscal archive must stay outside the 90-day operational purge.</summary>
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
    public void FiscalArchiveTables_IncludeInvoicesCreditNotesAndAttempts()
    {
        Assert.Contains("PlatformSubscriptionInvoices", OperationalPurgeExclusions.FiscalArchiveTables);
        Assert.Contains("PlatformSubscriptionCreditNotes", OperationalPurgeExclusions.FiscalArchiveTables);
        Assert.Contains("PlatformSubscriptionInvoiceAttempts", OperationalPurgeExclusions.FiscalArchiveTables);
        Assert.Contains("PlatformSubscriptionCreditNoteAttempts", OperationalPurgeExclusions.FiscalArchiveTables);
        Assert.True(OperationalPurgeExclusions.IsExcluded("PlatformSubscriptionInvoiceAttempts"));
        Assert.True(OperationalPurgeExclusions.IsExcluded("PlatformSubscriptionCreditNoteAttempts"));
        Assert.True(OperationalPurgeExclusions.IsExcluded("PlatformSubscriptionInvoices"));
    }
}
