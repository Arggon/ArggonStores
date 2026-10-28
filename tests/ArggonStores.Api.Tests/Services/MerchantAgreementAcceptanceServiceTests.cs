using ArggonStores.Application.Legal;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Store;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Services;

public class MerchantAgreementAcceptanceServiceTests
{
    private static (MerchantAgreementAcceptanceService Sut, Mock<IMerchantAgreementAcceptanceRepository> Repo, Mock<IUnitOfWork> Uow)
        Create(MerchantAgreementOptions? options = null)
    {
        var repo = new Mock<IMerchantAgreementAcceptanceRepository>();
        var uow = new Mock<IUnitOfWork>();
        var sut = new MerchantAgreementAcceptanceService(
            repo.Object, uow.Object, Options.Create(options ?? new MerchantAgreementOptions()));
        return (sut, repo, uow);
    }

    [Fact]
    public async Task GetStatus_NoRows_NotCurrent()
    {
        var (sut, repo, _) = Create();
        repo.Setup(r => r.GetLatestByStoreAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance>());

        var status = await sut.GetStatusAsync(Guid.NewGuid());

        Assert.False(status.AllCurrent);
        Assert.False(status.TermsCurrent);
        Assert.False(status.DpaCurrent);
        Assert.Equal(MerchantAgreementOptions.DefaultTermsVersion, status.CurrentTermsVersion);
    }

    [Fact]
    public async Task GetStatus_MatchingVersions_AllCurrent()
    {
        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var at = DateTime.UtcNow;
        var latest = new Dictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance>
        {
            [MerchantAgreementDocumentType.Terms] = MerchantAgreementAcceptance.Create(
                storeId, userId, MerchantAgreementDocumentType.Terms, MerchantAgreementOptions.DefaultTermsVersion, at),
            [MerchantAgreementDocumentType.Dpa] = MerchantAgreementAcceptance.Create(
                storeId, userId, MerchantAgreementDocumentType.Dpa, MerchantAgreementOptions.DefaultDpaVersion, at),
        };
        var (sut, repo, _) = Create();
        repo.Setup(r => r.GetLatestByStoreAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(latest);

        var status = await sut.GetStatusAsync(storeId);

        Assert.True(status.AllCurrent);
        Assert.True(await sut.HasAcceptedCurrentAsync(storeId));
    }

    [Fact]
    public async Task GetStatus_StaleVersion_NotCurrent()
    {
        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var at = DateTime.UtcNow;
        var latest = new Dictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance>
        {
            [MerchantAgreementDocumentType.Terms] = MerchantAgreementAcceptance.Create(
                storeId, userId, MerchantAgreementDocumentType.Terms, "old-version", at),
            [MerchantAgreementDocumentType.Dpa] = MerchantAgreementAcceptance.Create(
                storeId, userId, MerchantAgreementDocumentType.Dpa, MerchantAgreementOptions.DefaultDpaVersion, at),
        };
        var (sut, repo, _) = Create();
        repo.Setup(r => r.GetLatestByStoreAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(latest);

        var status = await sut.GetStatusAsync(storeId);

        Assert.False(status.TermsCurrent);
        Assert.True(status.DpaCurrent);
        Assert.False(status.AllCurrent);
    }

    [Fact]
    public async Task AcceptCurrent_NeitherFlag_ValidationError()
    {
        var (sut, _, uow) = Create();

        var result = await sut.AcceptCurrentAsync(
            Guid.NewGuid(), Guid.NewGuid(), new AcceptMerchantAgreementDto(), null, null);

        Assert.True(result.IsError);
        Assert.Equal("MerchantAgreement.AcceptanceRequired", result.FirstError.Code);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AcceptCurrent_InsertsOnlyStaleDocuments_WithServerVersions()
    {
        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var latest = new Dictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance>
        {
            [MerchantAgreementDocumentType.Dpa] = MerchantAgreementAcceptance.Create(
                storeId, userId, MerchantAgreementDocumentType.Dpa, MerchantAgreementOptions.DefaultDpaVersion, DateTime.UtcNow),
        };
        var added = new List<MerchantAgreementAcceptance>();
        var (sut, repo, uow) = Create();
        repo.Setup(r => r.GetLatestByStoreAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => latest);
        repo.Setup(r => r.Add(It.IsAny<MerchantAgreementAcceptance>()))
            .Callback<MerchantAgreementAcceptance>(a =>
            {
                added.Add(a);
                latest[a.DocumentType] = a;
            });

        var result = await sut.AcceptCurrentAsync(
            storeId, userId,
            new AcceptMerchantAgreementDto { AcceptTerms = true, AcceptDpa = true },
            "203.0.113.9", "UA");

        Assert.False(result.IsError);
        Assert.True(result.Value.AllCurrent);
        Assert.Single(added);
        Assert.Equal(MerchantAgreementDocumentType.Terms, added[0].DocumentType);
        Assert.Equal(MerchantAgreementOptions.DefaultTermsVersion, added[0].DocumentVersion);
        Assert.Equal("203.0.113.9", added[0].IpAddress);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void RecordSignupAcceptances_AddsBothCurrentVersions()
    {
        var added = new List<MerchantAgreementAcceptance>();
        var (sut, repo, _) = Create();
        repo.Setup(r => r.Add(It.IsAny<MerchantAgreementAcceptance>()))
            .Callback<MerchantAgreementAcceptance>(added.Add);

        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        sut.RecordSignupAcceptances(storeId, userId, DateTime.UtcNow, null, null);

        Assert.Equal(2, added.Count);
        Assert.Contains(added, a => a.DocumentType == MerchantAgreementDocumentType.Terms
            && a.DocumentVersion == MerchantAgreementOptions.DefaultTermsVersion);
        Assert.Contains(added, a => a.DocumentType == MerchantAgreementDocumentType.Dpa
            && a.DocumentVersion == MerchantAgreementOptions.DefaultDpaVersion);
    }
}
