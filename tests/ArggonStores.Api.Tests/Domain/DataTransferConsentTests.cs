using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

public class DataTransferConsentTests
{
    private const string Sha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Fact]
    public void ForCustomer_RequiresTheCustomer()
    {
        Assert.Throws<DomainValidationException>(
            () => DataTransferConsent.ForCustomer(Guid.Empty, "Hostinger", "Brasil", "v1", Sha, "es-AR", DateTime.UtcNow));
    }

    [Fact]
    public void ForOrder_RequiresTheOrderAndTheStore()
    {
        Assert.Throws<DomainValidationException>(
            () => DataTransferConsent.ForOrder(Guid.Empty, Guid.NewGuid(), null, "Hostinger", "Brasil", "v1", Sha, "es-AR", DateTime.UtcNow));
        Assert.Throws<DomainValidationException>(
            () => DataTransferConsent.ForOrder(Guid.NewGuid(), Guid.Empty, null, "Hostinger", "Brasil", "v1", Sha, "es-AR", DateTime.UtcNow));
    }

    [Fact]
    public void ForStore_RequiresTheStore()
    {
        Assert.Throws<DomainValidationException>(
            () => DataTransferConsent.ForStore(Guid.Empty, "Hostinger", "Brasil", "v1", Sha, "es-AR", DateTime.UtcNow));
    }

    [Fact]
    public void Create_TrimsTheTextNormalizesTheDigest_AndCutsLongRequestData()
    {
        var consent = DataTransferConsent.ForStore(
            Guid.NewGuid(),
            "  Hostinger  ",
            " Brasil ",
            " 2026-12-11 ",
            " " + Sha.ToUpperInvariant() + " ",
            " es-AR ",
            DateTime.UtcNow,
            new string('9', 100),
            new string('u', 600));

        Assert.Equal(DataTransferConsentSubjectKind.Store, consent.SubjectKind);
        Assert.Equal("Hostinger", consent.Provider);
        Assert.Equal("Brasil", consent.Country);
        Assert.Equal("2026-12-11", consent.TextVersion);
        Assert.Equal(Sha, consent.TextSha256);
        Assert.Equal("es-AR", consent.Locale);
        Assert.Equal(DataTransferConsent.IpAddressMaxLength, consent.IpAddress!.Length);
        Assert.Equal(DataTransferConsent.UserAgentMaxLength, consent.UserAgent!.Length);
        Assert.NotEqual(Guid.Empty, consent.Id);
    }

    [Fact]
    public void Create_LeavesBlankRequestDataAsNull()
    {
        var consent = DataTransferConsent.ForCustomer(
            Guid.NewGuid(), "Hostinger", "Brasil", "v1", Sha, "es-AR", DateTime.UtcNow, "  ", null);

        Assert.Null(consent.IpAddress);
        Assert.Null(consent.UserAgent);
    }

    [Fact]
    public void Create_RejectsATextThatIsNotASha256Digest()
    {
        var at = DateTime.UtcNow;
        string[] notADigest = ["short", Sha[..^1], Sha + "a", Sha[..^1] + "h", Sha[..^1] + "g", new string('g', 64)];

        foreach (var sha in notADigest)
        {
            Assert.Throws<DomainValidationException>(
                () => DataTransferConsent.ForCustomer(Guid.NewGuid(), "Hostinger", "Brasil", "v1", sha, "es-AR", at));
        }
    }

    [Theory]
    [InlineData("", "Brasil", "v1", "es-AR")]
    [InlineData("Hostinger", " ", "v1", "es-AR")]
    [InlineData("Hostinger", "Brasil", "", "es-AR")]
    [InlineData("Hostinger", "Brasil", "v1", " ")]
    [InlineData("Hostinger", "Brasil", "v1", null)]
    public void Create_RequiresTheProviderTheCountryTheVersionAndTheLocale(
        string provider, string country, string textVersion, string? locale)
    {
        Assert.Throws<DomainValidationException>(
            () => DataTransferConsent.ForCustomer(Guid.NewGuid(), provider, country, textVersion, Sha, locale!, DateTime.UtcNow));
    }

    [Fact]
    public void Create_RejectsValuesLongerThanTheirColumn()
    {
        var at = DateTime.UtcNow;

        Assert.Throws<DomainValidationException>(
            () => DataTransferConsent.ForCustomer(
                Guid.NewGuid(), new string('p', DataTransferConsent.ProviderMaxLength + 1), "Brasil", "v1", Sha, "es-AR", at));
        Assert.Throws<DomainValidationException>(
            () => DataTransferConsent.ForCustomer(
                Guid.NewGuid(), "Hostinger", new string('c', DataTransferConsent.CountryMaxLength + 1), "v1", Sha, "es-AR", at));
        Assert.Throws<DomainValidationException>(
            () => DataTransferConsent.ForCustomer(
                Guid.NewGuid(), "Hostinger", "Brasil", new string('v', DataTransferConsent.TextVersionMaxLength + 1), Sha, "es-AR", at));
    }
}
