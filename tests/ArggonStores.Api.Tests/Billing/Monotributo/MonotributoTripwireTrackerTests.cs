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
    public async Task Sweep_RecategorizationWatch_WritesAudit_Idempotent()
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var evalArt = new DateOnly(2026, 11, 9);
        var rollingAmt = 8_406_587.32m; // exactly 70% of A
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(new DateOnly(2025, 11, 9), new DateOnly(2026, 11, 9), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(rollingAmt, new DateOnly(2025, 11, 9))); // 12 months → no annualized

        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        mrr.Setup(m => m.SumPayingMrrArsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0m);

        var sut = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: true, now);
        Assert.Equal(1, await sut.SweepAsync());
        Assert.Contains(audits, a =>
            a.Track == MonotributoTripwireAudit.Tracks.Recategorization
            && a.Level == MonotributoTripwireAudit.Levels.Watch
            && a.MetricValueArs == rollingAmt
            && a.CapLabel == "A 2026-08");
        Assert.Equal(0, await sut.SweepAsync());
        Assert.Single(audits);
    }

    [Fact]
    public async Task Sweep_BothTracks_IndependentLevels()
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        // Above A breach and above K watch
        var rollingAmt = 90_000_000m;
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(rollingAmt, new DateOnly(2025, 11, 9)));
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
    [InlineData(1, "2026-10-09")]  // 1 month → annualize ×12
    [InlineData(5, "2026-06-09")]  // 5 months
    public async Task Sweep_Annualized_WhenHistoryUnder12Months(int months, string firstInvoice)
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        // rolling such that annualized hits A watch but rolling itself does not
        // annualized = rolling * 12 / months >= 8_406_587.32
        // for 1 month: rolling >= 8_406_587.32 / 12 ≈ 700_548.94 → use 700_549
        // for 5 months: rolling >= 8_406_587.32 * 5 / 12 ≈ 3_502_744.72
        var rollingAmt = months == 1 ? 700_549m : 3_502_745m;
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(rollingAmt, DateOnly.Parse(firstInvoice)));
        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var mrr = new Mock<IMonotributoPayingMrrQuery>(MockBehavior.Strict);
        mrr.Setup(m => m.SumPayingMrrArsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0m);

        var sut = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: false, now);
        await sut.SweepAsync();
        Assert.Contains(audits, a =>
            a.Track == MonotributoTripwireAudit.Tracks.AnnualizedRecategorization
            && a.IsAnnualized
            && a.MonthsOfHistory == months
            && a.Level == MonotributoTripwireAudit.Levels.Watch);
        Assert.DoesNotContain(audits, a =>
            a.Track == MonotributoTripwireAudit.Tracks.Recategorization);
    }

    [Fact]
    public async Task Sweep_NoAnnualized_WhenHistory12OrMoreMonths()
    {
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var rolling = new Mock<IMonotributoRollingIngresoQuery>(MockBehavior.Strict);
        rolling.Setup(r => r.GetSnapshotAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MonotributoRollingIngresoSnapshot(100m, new DateOnly(2025, 11, 9))); // 12 months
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
            .ReturnsAsync(800_000m); // ×12 = 9_600_000 ≥ 70% of A

        var audits = new List<MonotributoTripwireAudit>();
        var repo = BuildRecordingRepo(audits);
        var sut = CreateSut(rolling.Object, repo.Object, mrr.Object, flagOn: true, projection: true, now);
        await sut.SweepAsync();
        Assert.Contains(audits, a =>
            a.Track == MonotributoTripwireAudit.Tracks.ProjectionRecategorization
            && a.IsProjection
            && a.Level == MonotributoTripwireAudit.Levels.Watch
            && a.MetricValueArs == 9_600_000m
            && a.CapLabel == "A 2026-08");
        Assert.DoesNotContain(audits, a => a.IsProjection && a.Level != MonotributoTripwireAudit.Levels.Watch);
    }

    private static Mock<IMonotributoTripwireAuditRepository> BuildRecordingRepo(List<MonotributoTripwireAudit> audits)
    {
        var repo = new Mock<IMonotributoTripwireAuditRepository>(MockBehavior.Strict);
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
            MonotributoCapArs = MonotributoTripwireEvaluator.DefaultRecategorizationCapArs,
            MonotributoCapLabel = "A 2026-08",
            MonotributoExitCapArs = MonotributoTripwireEvaluator.DefaultRegimeExitCapArs,
            MonotributoExitCapLabel = "K 2026-08",
            MonotributoWatchRatio = 0.70m,
            MonotributoUrgentRatio = 0.85m,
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
