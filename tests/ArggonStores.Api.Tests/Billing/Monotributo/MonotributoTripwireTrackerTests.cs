using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Monotributo;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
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

    private static Mock<IMonotributoTripwireAuditRepository> BuildRecordingRepo(List<MonotributoTripwireAudit> audits)
    {
        var repo = new Mock<IMonotributoTripwireAuditRepository>(MockBehavior.Strict);
        repo.Setup(a => a.GetLatestLevelForTrackAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string track, CancellationToken _) =>
                audits.Where(x => x.Track == track).OrderByDescending(x => x.CreatedAtUtc).Select(x => x.Level).FirstOrDefault());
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
        DateTime now)
    {
        var options = new BillingOptions
        {
            MonotributoTripwireEnabled = flagOn,
            MonotributoCapArs = MonotributoDefaults.RecategorizationCapArs,
            MonotributoCapLabel = MonotributoDefaults.RecategorizationCapLabel,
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
            NullLogger<MonotributoTripwireTracker>.Instance);
    }

    private sealed class FakeTime(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
    }
}
