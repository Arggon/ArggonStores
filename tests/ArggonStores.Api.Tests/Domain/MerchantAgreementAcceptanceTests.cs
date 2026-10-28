using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

/// <summary>#1004 domain rules for append-only click-wrap rows.</summary>
public class MerchantAgreementAcceptanceTests
{
    [Fact]
    public void Create_PersistsServerVersionAndTruncatesAuditFields()
    {
        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var at = DateTime.UtcNow;
        var longUa = new string('a', 600);

        var row = MerchantAgreementAcceptance.Create(
            storeId, userId, MerchantAgreementDocumentType.Terms, "  2026-10-28-draft-744  ", at,
            ipAddress: " 2001:db8::1 ", userAgent: longUa);

        Assert.Equal(storeId, row.StoreId);
        Assert.Equal(userId, row.UserId);
        Assert.Equal(MerchantAgreementDocumentType.Terms, row.DocumentType);
        Assert.Equal("2026-10-28-draft-744", row.DocumentVersion);
        Assert.Equal(at, row.AcceptedAtUtc);
        Assert.Equal("2001:db8::1", row.IpAddress);
        Assert.Equal(512, row.UserAgent!.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankVersion_Throws(string? version)
    {
        Assert.Throws<DomainValidationException>(() =>
            MerchantAgreementAcceptance.Create(
                Guid.NewGuid(), Guid.NewGuid(), MerchantAgreementDocumentType.Dpa, version!, DateTime.UtcNow));
    }

    [Fact]
    public void Create_EmptyStoreOrUser_Throws()
    {
        Assert.Throws<DomainValidationException>(() =>
            MerchantAgreementAcceptance.Create(
                Guid.Empty, Guid.NewGuid(), MerchantAgreementDocumentType.Terms, "v1", DateTime.UtcNow));
        Assert.Throws<DomainValidationException>(() =>
            MerchantAgreementAcceptance.Create(
                Guid.NewGuid(), Guid.Empty, MerchantAgreementDocumentType.Terms, "v1", DateTime.UtcNow));
    }
}
