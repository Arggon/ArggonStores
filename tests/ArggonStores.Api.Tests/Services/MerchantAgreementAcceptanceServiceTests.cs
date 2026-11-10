using ArggonStores.Application.Legal;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Store;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace ArggonStores.Tests.Services;

public class MerchantAgreementAcceptanceServiceTests
{
    private const string ShaTerms = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string ShaDpa = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    private static (
        MerchantAgreementAcceptanceService Sut,
        Mock<IMerchantAgreementAcceptanceRepository> Repo,
        Mock<IMerchantAgreementDocumentRepository> Docs,
        Mock<IUnitOfWork> Uow,
        FakeTimeProvider Clock)
        Create(MerchantAgreementOptions? options = null)
    {
        var repo = new Mock<IMerchantAgreementAcceptanceRepository>();
        var docs = new Mock<IMerchantAgreementDocumentRepository>();
        var uow = new Mock<IUnitOfWork>();
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-10-28T18:00:00Z"));
        // Most cases exercise the open path; the default-off gate is pinned in the Gate* tests below.
        var opts = options ?? new MerchantAgreementOptions { Published = true };

        docs.Setup(d => d.GetAsync(MerchantAgreementDocumentType.Terms, opts.TermsVersion, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((MerchantAgreementDocumentType _, string ver, string loc, CancellationToken __) =>
                MerchantAgreementDocument.Create(MerchantAgreementDocumentType.Terms, ver, loc, "terms-body\n", clock.GetUtcNow().UtcDateTime));
        // Override sha by recreating with known body that hashes to... easier: setup Callback returning crafted via reflection? 
        // Domain Create computes sha from body. Use fixed bodies whose hashes we assert are non-empty server-side.
        docs.Setup(d => d.GetAsync(MerchantAgreementDocumentType.Dpa, opts.DpaVersion, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((MerchantAgreementDocumentType _, string ver, string loc, CancellationToken __) =>
                MerchantAgreementDocument.Create(MerchantAgreementDocumentType.Dpa, ver, loc, "dpa-body\n", clock.GetUtcNow().UtcDateTime));

        // Re-bind Terms with explicit body
        docs.Setup(d => d.GetAsync(MerchantAgreementDocumentType.Terms, opts.TermsVersion, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((MerchantAgreementDocumentType _, string ver, string loc, CancellationToken __) =>
                MerchantAgreementDocument.Create(MerchantAgreementDocumentType.Terms, ver, loc, "terms-body\n", clock.GetUtcNow().UtcDateTime));

        var sut = new MerchantAgreementAcceptanceService(
            repo.Object, docs.Object, uow.Object, Options.Create(opts), clock);
        return (sut, repo, docs, uow, clock);
    }

    private static MerchantAgreementAcceptance Acceptance(
        Guid storeId, Guid userId, MerchantAgreementDocumentType type, string version, DateTime at) =>
        MerchantAgreementAcceptance.Create(
            storeId, userId, type, version,
            type == MerchantAgreementDocumentType.Terms ? ShaTerms : ShaDpa,
            "es-AR", UserRole.Manager, MerchantAgreementOptions.DefaultCheckboxLabelVersion, at);

    [Fact]
    public async Task GetStatus_NoRows_NotCurrent()
    {
        var (sut, repo, _, _, _) = Create();
        repo.Setup(r => r.GetLatestByStoreAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance>());

        var status = await sut.GetStatusAsync(Guid.NewGuid());

        Assert.False(status.AllCurrent);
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
            [MerchantAgreementDocumentType.Terms] = Acceptance(storeId, userId, MerchantAgreementDocumentType.Terms, MerchantAgreementOptions.DefaultTermsVersion, at),
            [MerchantAgreementDocumentType.Dpa] = Acceptance(storeId, userId, MerchantAgreementDocumentType.Dpa, MerchantAgreementOptions.DefaultDpaVersion, at),
        };
        var (sut, repo, _, _, _) = Create();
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
            [MerchantAgreementDocumentType.Terms] = Acceptance(storeId, userId, MerchantAgreementDocumentType.Terms, "old-version", at),
            [MerchantAgreementDocumentType.Dpa] = Acceptance(storeId, userId, MerchantAgreementDocumentType.Dpa, MerchantAgreementOptions.DefaultDpaVersion, at),
        };
        var (sut, repo, _, _, _) = Create();
        repo.Setup(r => r.GetLatestByStoreAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(latest);

        var status = await sut.GetStatusAsync(storeId);

        Assert.False(status.TermsCurrent);
        Assert.True(status.DpaCurrent);
        Assert.False(status.AllCurrent);
    }

    [Fact]
    public async Task GetStatus_OnlyDraft744TermsAcceptance_TermsCurrentFalse()
    {
        // Security P3: a store that accepted only the superseded Terms draft-744
        // must not report TermsCurrent while Options point at the current Options Terms version.
        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var at = DateTime.UtcNow;
        var latest = new Dictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance>
        {
            [MerchantAgreementDocumentType.Terms] = Acceptance(
                storeId, userId, MerchantAgreementDocumentType.Terms, "2026-10-28-draft-744", at),
        };
        var (sut, repo, _, _, _) = Create();
        repo.Setup(r => r.GetLatestByStoreAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(latest);

        var status = await sut.GetStatusAsync(storeId);

        Assert.Equal("2026-10-28-draft-744", status.AcceptedTermsVersion);
        Assert.Equal(MerchantAgreementOptions.DefaultTermsVersion, status.CurrentTermsVersion);
        Assert.NotEqual("2026-10-28-draft-744", MerchantAgreementOptions.DefaultTermsVersion);
        Assert.False(status.TermsCurrent);
        Assert.False(status.DpaCurrent);
        Assert.False(status.AllCurrent);
        Assert.False(await sut.HasAcceptedCurrentAsync(storeId));
    }

    [Fact]
    public async Task GetStatus_OnlyDraft744DpaAcceptance_DpaCurrentFalse()
    {
        // Security P3 twin for #1062 / draft-2: a store that accepted only the superseded DPA draft-744
        // must not report DpaCurrent while Options point at draft-2.
        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var at = DateTime.UtcNow;
        var latest = new Dictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance>
        {
            [MerchantAgreementDocumentType.Dpa] = Acceptance(
                storeId, userId, MerchantAgreementDocumentType.Dpa, "2026-10-28-draft-744", at),
        };
        var (sut, repo, _, _, _) = Create();
        repo.Setup(r => r.GetLatestByStoreAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(latest);

        var status = await sut.GetStatusAsync(storeId);

        Assert.Equal("2026-10-28-draft-744", status.AcceptedDpaVersion);
        Assert.Equal(MerchantAgreementOptions.DefaultDpaVersion, status.CurrentDpaVersion);
        Assert.NotEqual("2026-10-28-draft-744", MerchantAgreementOptions.DefaultDpaVersion);
        Assert.False(status.DpaCurrent);
        Assert.False(status.TermsCurrent);
        Assert.False(status.AllCurrent);
        Assert.False(await sut.HasAcceptedCurrentAsync(storeId));
    }

    [Fact]
    public async Task AcceptCurrent_NeitherFlag_ValidationError()
    {
        var (sut, _, _, uow, _) = Create();

        var result = await sut.AcceptCurrentAsync(
            Guid.NewGuid(), Guid.NewGuid(), UserRole.Manager, new AcceptMerchantAgreementDto(), null, null);

        Assert.True(result.IsError);
        Assert.Equal("MerchantAgreement.AcceptanceRequired", result.FirstError.Code);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AcceptCurrent_InsertsOnlyStaleDocuments_WithServerShaAndClock()
    {
        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var latest = new Dictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance>
        {
            [MerchantAgreementDocumentType.Dpa] = Acceptance(
                storeId, userId, MerchantAgreementDocumentType.Dpa, MerchantAgreementOptions.DefaultDpaVersion, DateTime.UtcNow),
        };
        var added = new List<MerchantAgreementAcceptance>();
        var (sut, repo, _, uow, clock) = Create();
        repo.Setup(r => r.GetLatestByStoreAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => latest);
        repo.Setup(r => r.Add(It.IsAny<MerchantAgreementAcceptance>()))
            .Callback<MerchantAgreementAcceptance>(a =>
            {
                added.Add(a);
                latest[a.DocumentType] = a;
            });

        var result = await sut.AcceptCurrentAsync(
            storeId, userId, UserRole.Manager,
            new AcceptMerchantAgreementDto { AcceptTerms = true, AcceptDpa = true, Locale = "es-AR" },
            "203.0.113.9", "UA");

        Assert.False(result.IsError);
        Assert.True(result.Value.AllCurrent);
        Assert.Single(added);
        Assert.Equal(MerchantAgreementDocumentType.Terms, added[0].DocumentType);
        Assert.Equal(MerchantAgreementOptions.DefaultTermsVersion, added[0].DocumentVersion);
        Assert.Equal(64, added[0].DocumentSha256.Length);
        Assert.Equal("es-AR", added[0].Locale);
        Assert.Equal(UserRole.Manager, added[0].AcceptedByRole);
        Assert.Equal(MerchantAgreementOptions.DefaultCheckboxLabelVersion, added[0].CheckboxLabelVersion);
        Assert.True(added[0].CheckboxStartedUnticked);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, added[0].AcceptedAtUtc);
        Assert.Equal("203.0.113.9", added[0].IpAddress);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RecordSignupAcceptances_AddsBothCurrentVersionsWithSha()
    {
        var added = new List<MerchantAgreementAcceptance>();
        var (sut, repo, _, _, clock) = Create();
        repo.Setup(r => r.Add(It.IsAny<MerchantAgreementAcceptance>()))
            .Callback<MerchantAgreementAcceptance>(added.Add);

        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        await sut.RecordSignupAcceptancesAsync(
            storeId, userId, UserRole.Manager, "es-AR", clock.GetUtcNow().UtcDateTime, null, null);

        Assert.Equal(2, added.Count);
        Assert.All(added, a =>
        {
            Assert.Equal(64, a.DocumentSha256.Length);
            Assert.Equal("es-AR", a.Locale);
            Assert.Equal(UserRole.Manager, a.AcceptedByRole);
            Assert.True(a.CheckboxStartedUnticked);
        });
        Assert.Contains(added, a => a.DocumentType == MerchantAgreementDocumentType.Terms
            && a.DocumentVersion == MerchantAgreementOptions.DefaultTermsVersion);
        Assert.Contains(added, a => a.DocumentType == MerchantAgreementDocumentType.Dpa
            && a.DocumentVersion == MerchantAgreementOptions.DefaultDpaVersion);
    }

    [Fact]
    public async Task GetCurrentVersions_ReturnsServerShaForLocale()
    {
        var (sut, _, _, _, _) = Create();
        var dto = await sut.GetCurrentVersionsAsync("es-AR");
        Assert.Equal(MerchantAgreementOptions.DefaultTermsVersion, dto.TermsVersion);
        Assert.Equal(64, dto.TermsSha256.Length);
        Assert.Equal(64, dto.DpaSha256.Length);
        Assert.Equal(MerchantAgreementOptions.DefaultCheckboxLabelVersion, dto.CheckboxLabelVersion);
        Assert.Equal("es-AR", dto.Locale);
    }

    [Fact]
    public async Task GetAcceptedTermsDocument_NoAcceptance_ReturnsNull()
    {
        var (sut, repo, docs, _, _) = Create();
        var storeId = Guid.NewGuid();
        repo.Setup(r => r.GetLatestByStoreAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance>());

        var result = await sut.GetAcceptedTermsDocumentAsync(storeId);

        Assert.Null(result);
        docs.Verify(
            d => d.GetAsync(It.IsAny<MerchantAgreementDocumentType>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetAcceptedTermsDocument_MatchingSnapshot_ReturnsBodyAndMetadata()
    {
        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var at = DateTime.Parse("2026-11-01T15:30:00Z").ToUniversalTime();
        var body = "acuerdo-aceptado-body\n";
        var doc = MerchantAgreementDocument.Create(
            MerchantAgreementDocumentType.Terms, "2026-11-02-draft-3", "es-AR", body, at);
        var acceptance = MerchantAgreementAcceptance.Create(
            storeId, userId, MerchantAgreementDocumentType.Terms, doc.Version, doc.Sha256, doc.Locale,
            UserRole.Manager, MerchantAgreementOptions.DefaultCheckboxLabelVersion, at);

        var (sut, repo, docs, _, _) = Create();
        repo.Setup(r => r.GetLatestByStoreAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance>
            {
                [MerchantAgreementDocumentType.Terms] = acceptance,
            });
        docs.Setup(d => d.GetAsync(MerchantAgreementDocumentType.Terms, doc.Version, doc.Locale, It.IsAny<CancellationToken>()))
            .ReturnsAsync(doc);

        var result = await sut.GetAcceptedTermsDocumentAsync(storeId);

        Assert.NotNull(result);
        Assert.Equal(doc.Version, result!.Version);
        Assert.Equal(doc.Locale, result.Locale);
        Assert.Equal(doc.Sha256, result.Sha256);
        Assert.Equal(body, result.BodyText);
        Assert.Equal(new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc)), result.AcceptedAtUtc);
    }

    [Fact]
    public async Task GetAcceptedTermsDocument_ShaMismatch_ReturnsNull()
    {
        var storeId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var at = DateTime.UtcNow;
        var doc = MerchantAgreementDocument.Create(
            MerchantAgreementDocumentType.Terms, "2026-11-02-draft-3", "es-AR", "body-a\n", at);
        var acceptance = MerchantAgreementAcceptance.Create(
            storeId, userId, MerchantAgreementDocumentType.Terms, doc.Version,
            new string('c', 64), doc.Locale, UserRole.Manager,
            MerchantAgreementOptions.DefaultCheckboxLabelVersion, at);

        var (sut, repo, docs, _, _) = Create();
        repo.Setup(r => r.GetLatestByStoreAsync(storeId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<MerchantAgreementDocumentType, MerchantAgreementAcceptance>
            {
                [MerchantAgreementDocumentType.Terms] = acceptance,
            });
        docs.Setup(d => d.GetAsync(MerchantAgreementDocumentType.Terms, doc.Version, doc.Locale, It.IsAny<CancellationToken>()))
            .ReturnsAsync(doc);

        Assert.Null(await sut.GetAcceptedTermsDocumentAsync(storeId));
    }

    // ── Release gate (Legal M1 on #1299): MerchantAgreement:Published default-off ──

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task AcceptCurrent_GateClosed_RefusesBeforeAnyReadOrWrite(bool terms, bool dpa)
    {
        var (sut, repo, docs, uow, _) = Create(new MerchantAgreementOptions());

        var result = await sut.AcceptCurrentAsync(
            Guid.NewGuid(), Guid.NewGuid(), UserRole.Manager,
            new AcceptMerchantAgreementDto { AcceptTerms = terms, AcceptDpa = dpa, Locale = "es-AR" },
            "203.0.113.9", "UA");

        Assert.True(result.IsError);
        Assert.Equal(ErrorOr.ErrorType.Validation, result.FirstError.Type);
        Assert.Equal(MerchantAgreementErrorCodes.AcceptanceClosed, result.FirstError.Code);
        // Coded + metadata => the controller emits ProblemDetails with a machine-readable code.
        Assert.NotNull(result.FirstError.Metadata);
        repo.Verify(r => r.GetLatestByStoreAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        repo.Verify(r => r.Add(It.IsAny<MerchantAgreementAcceptance>()), Times.Never);
        docs.Verify(
            d => d.GetAsync(It.IsAny<MerchantAgreementDocumentType>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RecordSignupAcceptances_GateClosed_ThrowsAndAddsNothing()
    {
        var (sut, repo, _, uow, clock) = Create(new MerchantAgreementOptions());

        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.RecordSignupAcceptancesAsync(
            Guid.NewGuid(), Guid.NewGuid(), UserRole.Manager, "es-AR", clock.GetUtcNow().UtcDateTime, null, null));

        repo.Verify(r => r.Add(It.IsAny<MerchantAgreementAcceptance>()), Times.Never);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetCurrentVersions_SelfSignupOpen_FollowsPublished(bool published)
    {
        var (sut, _, _, _, _) = Create(new MerchantAgreementOptions { Published = published });

        var dto = await sut.GetCurrentVersionsAsync("es-AR");

        Assert.Equal(published, dto.SelfSignupOpen);
    }
}
