using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

/// <summary>#1004 domain rules for append-only click-wrap rows.</summary>
public class MerchantAgreementAcceptanceTests
{
    private const string Sha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Fact]
    public void Create_PersistsServerFieldsAndTruncatesAudit()
    {
        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var at = DateTime.UtcNow;
        var longUa = new string('a', 600);

        var row = MerchantAgreementAcceptance.Create(
            storeId, userId, MerchantAgreementDocumentType.Terms, "  2026-10-28-draft-744  ",
            Sha, "es-AR", UserRole.Manager, "  2026-10-28-checkbox-v1  ", at,
            ipAddress: " 2001:db8::1 ", userAgent: longUa);

        Assert.Equal(storeId, row.StoreId);
        Assert.Equal(userId, row.UserId);
        Assert.Equal(MerchantAgreementDocumentType.Terms, row.DocumentType);
        Assert.Equal("2026-10-28-draft-744", row.DocumentVersion);
        Assert.Equal(Sha, row.DocumentSha256);
        Assert.Equal("es-AR", row.Locale);
        Assert.Equal(UserRole.Manager, row.AcceptedByRole);
        Assert.Equal("2026-10-28-checkbox-v1", row.CheckboxLabelVersion);
        Assert.True(row.CheckboxStartedUnticked);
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
                Guid.NewGuid(), Guid.NewGuid(), MerchantAgreementDocumentType.Dpa, version!,
                Sha, "es-AR", UserRole.Manager, "cb-v1", DateTime.UtcNow));
    }

    [Fact]
    public void Create_EmptyStoreOrUser_Throws()
    {
        Assert.Throws<DomainValidationException>(() =>
            MerchantAgreementAcceptance.Create(
                Guid.Empty, Guid.NewGuid(), MerchantAgreementDocumentType.Terms, "v1",
                Sha, "es-AR", UserRole.Manager, "cb-v1", DateTime.UtcNow));
        Assert.Throws<DomainValidationException>(() =>
            MerchantAgreementAcceptance.Create(
                Guid.NewGuid(), Guid.Empty, MerchantAgreementDocumentType.Terms, "v1",
                Sha, "es-AR", UserRole.Manager, "cb-v1", DateTime.UtcNow));
    }

    [Fact]
    public void Create_InvalidSha_Throws()
    {
        Assert.Throws<DomainValidationException>(() =>
            MerchantAgreementAcceptance.Create(
                Guid.NewGuid(), Guid.NewGuid(), MerchantAgreementDocumentType.Terms, "v1",
                "not-a-sha", "es-AR", UserRole.Manager, "cb-v1", DateTime.UtcNow));
    }

    [Fact]
    public void Document_ComputeSha256_IsStableForUtf8Lf()
    {
        var text = "hola\nmundo\n";
        var a = MerchantAgreementDocument.ComputeSha256Hex(text);
        var b = MerchantAgreementDocument.ComputeSha256Hex(text);
        Assert.Equal(a, b);
        Assert.Equal(64, a.Length);
    }
}
