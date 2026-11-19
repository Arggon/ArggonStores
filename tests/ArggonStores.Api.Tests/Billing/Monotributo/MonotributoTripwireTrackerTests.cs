using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Billing.Monotributo;

public sealed class MonotributoTripwireTrackerTests
{
    [Fact]
    public async Task Sweep_WhenFlagOff_IsNoOp()
    {
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        var sut = CreateSut(rolling.Object, flagOn: false, projection: true);
        Assert.Equal(0, await sut.SweepAsync());
        rolling.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Sweep_RecategorizationWatch_WritesAudit_LevelCrossingOnly()
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var rollingAmt = 8_406_587.32m;
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(new DateOnly(2025, 11, 10), new DateOnly(2026, 11, 9), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(rollingAmt, new DateOnly(2025, 10, 1))); // exact months ≥ 12 → no annualized

        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        mrr.Setup(m => m.SumPayingMrrArsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0m);

        var sut = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: true, now);
        Assert.Equal(1, await sut.SweepAsync());
        Assert.Contains(audits, a =>
            a.Track == MonotributoTripwireAudit.Tracks.Recategorization
            && a.Level == MonotributoTripwireAudit.Levels.Watch
            && a.CapLabel == MonotributoDefaults.RecategorizationCapLabel);

        // Same level next day → no new audit (crossing only).
        var nextDay = now.AddDays(1);
        var sut2 = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: true, nextDay);
        rolling.Setup(r => r.GetSnapshotAsync(new DateOnly(2025, 11, 11), new DateOnly(2026, 11, 10), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(rollingAmt, new DateOnly(2025, 10, 1)));
        Assert.Equal(0, await sut2.SweepAsync());
        Assert.Single(audits, a => !a.IsProjection && !a.IsAnnualized);
    }

    [Fact]
    public async Task Sweep_LevelChange_WatchToUrgent_WritesNewAudit()
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        mrr.Setup(m => m.SumPayingMrrArsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0m);

        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(8_406_587.32m, new DateOnly(2025, 10, 1)));
        var sut = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now);
        Assert.Equal(1, await sut.SweepAsync());

        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(10_207_998.88m, new DateOnly(2025, 10, 1)));
        var next = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now.AddDays(1));
        Assert.Equal(1, await next.SweepAsync());
        Assert.Contains(audits, a => a.Level == MonotributoTripwireAudit.Levels.Watch);
        Assert.Contains(audits, a => a.Level == MonotributoTripwireAudit.Levels.Urgent);
    }

    [Fact]
    public async Task Sweep_BothTracks_IndependentLevels()
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var rollingAmt = 90_000_000m;
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(rollingAmt, new DateOnly(2025, 10, 1)));
        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        mrr.Setup(m => m.SumPayingMrrArsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0m);

        var sut = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: true, now);
        var written = await sut.SweepAsync();
        Assert.Equal(2, written);
        Assert.Contains(audits, a => a.Track == MonotributoTripwireAudit.Tracks.Recategorization && a.Level == MonotributoTripwireAudit.Levels.Breach);
        Assert.Contains(audits, a => a.Track == MonotributoTripwireAudit.Tracks.RegimeExit && a.Level == MonotributoTripwireAudit.Levels.Watch);
    }

    [Theory]
    [InlineData("2026-10-09")]
    [InlineData("2026-06-09")]
    public async Task Sweep_Annualized_WhenHistoryUnder12Months(string firstInvoice)
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var first = DateOnly.Parse(firstInvoice);
        var months = MonotributoRollingIngresoMath.CountMonthsOfHistory(first, new DateOnly(2026, 11, 9));
        Assert.True(months < 12m);
        // Pick rolling so annualized hits A watch but rolling itself does not.
        var rollingAmt = decimal.Round(8_406_587.32m * months / 12m, 2, MidpointRounding.AwayFromZero) + 1.00m;
        // Ensure rolling itself is below watch.
        Assert.True(rollingAmt < 8_406_587.32m);

        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(rollingAmt, first));
        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        mrr.Setup(m => m.SumPayingMrrArsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0m);

        var sut = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now);
        await sut.SweepAsync();
        Assert.Contains(audits, a =>
            a.Track == MonotributoTripwireAudit.Tracks.AnnualizedRecategorization
            && a.IsAnnualized
            && a.Level == MonotributoTripwireAudit.Levels.Watch);
        Assert.DoesNotContain(audits, a => a.Track == MonotributoTripwireAudit.Tracks.Recategorization);
    }

    [Fact]
    public async Task Sweep_NoAnnualized_WhenHistory12OrMoreMonths()
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(100m, new DateOnly(2025, 10, 1)));
        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        var sut = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now);
        Assert.Equal(0, await sut.SweepAsync());
        Assert.DoesNotContain(audits, a => a.IsAnnualized);
    }

    [Fact]
    public async Task Sweep_Projection_LabeledAndOnByDefaultPath()
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(0m, null));
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        mrr.Setup(m => m.SumPayingMrrArsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(800_000m);

        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var sut = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: true, now);
        await sut.SweepAsync();
        Assert.Contains(audits, a =>
            a.Track == MonotributoTripwireAudit.Tracks.ProjectionRecategorization
            && a.IsProjection
            && a.Level == MonotributoTripwireAudit.Levels.Watch
            && a.MetricValueArs == 9_600_000m);
    }

    [Fact]
    public async Task Sweep_UtcToArt_After21Art_UsesPreviousArtDay()
    {
        // 2026-11-10 00:30Z = 2026-11-09 21:30 ART
        var now = DateTime.Parse("2026-11-10T00:30:00Z").ToUniversalTime();
        Assert.Equal(new DateOnly(2026, 11, 9), MonotributoArtCalendar.TodayArt(now));

        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(new DateOnly(2025, 11, 10), new DateOnly(2026, 11, 9), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(8_406_587.32m, new DateOnly(2025, 10, 1)));
        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        mrr.Setup(m => m.SumPayingMrrArsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0m);
        var sut = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now);
        Assert.Equal(1, await sut.SweepAsync());
        Assert.Equal(new DateOnly(2026, 11, 9), audits[0].EvaluationDateArt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("201111111")]
    [InlineData("2011111111A")]
    public async Task Sweep_WhenIssuerCuitMissingOrInvalid_SkipsTotal_LogsError_DoesNotQuery(string cuit)
    {
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        var repo = new Mock<IMonotributoTripwireAuditRepository>(MockBehavior.Strict);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        var log = new CapturingLogger<MonotributoTripwireTracker>();
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();

        var sut = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now, issuerCuit: cuit, logger: log);
        Assert.Equal(0, await sut.SweepAsync());
        rolling.VerifyNoOtherCalls();
        repo.VerifyNoOtherCalls();
        mrr.VerifyNoOtherCalls();
        Assert.Contains(log.Entries, e =>
            e.Level == LogLevel.Error
            && e.Message.Contains("monotributo tripwire skipped: issuer CUIT not configured", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Entries, e => e.Message.Contains(cuit.Trim(), StringComparison.Ordinal) && cuit.Trim().Length > 0);
    }

    [Fact]
    public async Task Sweep_WhenIssuerNotFound_Skips_LogsError_DoesNotWriteAudit()
    {
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(10_000m, new DateOnly(2026, 5, 1), IssuerFound: false));
        var repo = new Mock<IMonotributoTripwireAuditRepository>(MockBehavior.Strict);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        var log = new CapturingLogger<MonotributoTripwireTracker>();
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();

        var sut = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now, logger: log);
        Assert.Equal(0, await sut.SweepAsync());
        rolling.Verify(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Once);
        repo.VerifyNoOtherCalls();
        mrr.VerifyNoOtherCalls();
        Assert.Contains(log.Entries, e =>
            e.Level == LogLevel.Error
            && e.Message == "monotributo tripwire skipped: issuer not found");
        Assert.DoesNotContain(log.Entries, e => e.Message.Contains("20111111112", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Sweep_WhenIssuerCuitHasDashes_StillRuns()
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(8_406_587.32m, new DateOnly(2025, 10, 1)));
        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);

        var sut = CreateSut(
            rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now,
            issuerCuit: "20-11111111-2");
        Assert.Equal(1, await sut.SweepAsync());
        rolling.Verify(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Sweep_WatchThenNoneThenWatch_RecordsClearAndRecrosses()
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);

        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(8_406_587.32m, new DateOnly(2025, 10, 1)));
        var watch = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now);
        Assert.Equal(1, await watch.SweepAsync());

        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(100m, new DateOnly(2025, 10, 1)));
        var cleared = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now.AddDays(1));
        Assert.Equal(1, await cleared.SweepAsync());
        Assert.Contains(audits, a => a.Level == MonotributoTripwireAudit.Levels.None && !a.IsProjection && !a.IsAnnualized);

        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(8_406_587.32m, new DateOnly(2025, 10, 1)));
        var recross = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now.AddDays(2));
        Assert.Equal(1, await recross.SweepAsync());
        Assert.Equal(2, audits.Count(a => a.Level == MonotributoTripwireAudit.Levels.Watch && !a.IsProjection && !a.IsAnnualized));
    }

    [Fact]
    public async Task Sweep_UrgentToWatch_WritesNewAudit()
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);

        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(10_207_998.88m, new DateOnly(2025, 10, 1)));
        var urgent = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now);
        Assert.Equal(1, await urgent.SweepAsync());
        Assert.Contains(audits, a => a.Level == MonotributoTripwireAudit.Levels.Urgent);

        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(8_406_587.32m, new DateOnly(2025, 10, 1)));
        var down = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now.AddDays(1));
        Assert.Equal(1, await down.SweepAsync());
        Assert.Contains(audits, a => a.Level == MonotributoTripwireAudit.Levels.Watch);
    }

    [Fact]
    public async Task Sweep_CapLabelChangeAtSameLevel_WritesNewAudit()
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(8_406_587.32m, new DateOnly(2025, 10, 1)));

        var first = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now);
        Assert.Equal(1, await first.SweepAsync());

        var relabeled = CreateSut(
            rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now.AddDays(1),
            capLabel: "B 2026-08");
        Assert.Equal(1, await relabeled.SweepAsync());
        Assert.Equal(2, audits.Count(a => a.Level == MonotributoTripwireAudit.Levels.Watch && !a.IsProjection && !a.IsAnnualized));
        Assert.Contains(audits, a => a.CapLabel == "B 2026-08");
    }

    [Fact]
    public async Task Sweep_NoneWithNoPriorAudit_DoesNotWrite()
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(100m, new DateOnly(2025, 10, 1)));
        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        var sut = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now);
        Assert.Equal(0, await sut.SweepAsync());
        Assert.Empty(audits);
    }

    private static Mock<IMonotributoTripwireAuditRepository> BuildRecordingRepo(List<MonotributoTripwireAudit> audits)
    {
        var repo = new Mock<IMonotributoTripwireAuditRepository>(MockBehavior.Strict);
        repo.Setup(a => a.GetLatestForTrackAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string track, CancellationToken _) =>
            {
                var latest = audits
                    .Where(x => x.Track == track)
                    .OrderByDescending(x => x.EvaluationDateArt)
                    .ThenByDescending(x => x.CreatedAtUtc)
                    .FirstOrDefault();
                return latest is null
                    ? (MonotributoTripwireLatestState?)null
                    : new MonotributoTripwireLatestState(latest.Level, latest.CapLabel, latest.CapArs);
            });
        repo.Setup(a => a.ExistsAsync(It.IsAny<DateOnly>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DateOnly d, string track, string level, CancellationToken _) =>
                audits.Any(x => x.EvaluationDateArt == d && x.Track == track && x.Level == level));
        repo.Setup(a => a.TryAddAsync(It.IsAny<MonotributoTripwireAudit>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((MonotributoTripwireAudit a, CancellationToken _) =>
            {
                if (audits.Any(x => x.EvaluationDateArt == a.EvaluationDateArt && x.Track == a.Track && x.Level == a.Level))
                    return false;
                audits.Add(a);
                return true;
            });
        return repo;
    }

    private static MonotributoTripwireTracker CreateSut(
        IMonotributoRollingIngresoQuery rolling,
        bool flagOn,
        bool projection) =>
        CreateSut(
            rolling,
            new Mock<IMonotributoTripwireAuditRepository>(MockBehavior.Strict).Object,
            new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict).Object,
            flagOn,
            projection,
            DateTime.UtcNow);

    private static MonotributoTripwireTracker CreateSut(
        IMonotributoRollingIngresoQuery rolling,
        IMonotributoTripwireAuditRepository audits,
        IMonotributoPayingMrrQuery mrr,
        bool flagOn,
        bool projection,
        DateTime now,
        string issuerCuit = "20111111112",
        ILogger<MonotributoTripwireTracker>? logger = null,
        string? capLabel = null)
    {
        var options = new BillingOptions
        {
            MonotributoTripwireEnabled = flagOn,
            MonotributoIssuerCuit = issuerCuit,
            MonotributoCapArs = MonotributoDefaults.RecategorizationCapArs,
            MonotributoCapLabel = capLabel ?? MonotributoDefaults.RecategorizationCapLabel,
            MonotributoExitCapArs = MonotributoDefaults.RegimeExitCapArs,
            MonotributoExitCapLabel = MonotributoDefaults.RegimeExitCapLabel,
            MonotributoWatchRatio = MonotributoDefaults.WatchRatio,
            MonotributoUrgentRatio = MonotributoDefaults.UrgentRatio,
            MonotributoTripwireProjectionEnabled = projection,
        };
        return new MonotributoTripwireTracker(
            Options.Create(options),
            rolling,
            mrr,
            audits,
            new FakeTime(now),
            logger ?? NullLogger<MonotributoTripwireTracker>.Instance);
    }

    private sealed class FakeTime(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
    }
}
