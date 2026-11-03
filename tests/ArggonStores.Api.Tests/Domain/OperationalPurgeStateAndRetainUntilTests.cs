using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

public class OperationalPurgeStateAndRetainUntilTests
{
    [Fact]
    public void RetainUntil_Equals_FiscalYearEnd_Plus_ConfiguredYears()
    {
        var fye = new DateOnly(2026, 12, 31);
        Assert.Equal(new DateOnly(2036, 12, 31), FiscalArchiveGuards.ComputeRetainUntil(fye, 10));
        FiscalArchiveGuards.ValidateRetainUntilFormula(fye, new DateOnly(2036, 12, 31), 10);
        Assert.Throws<DomainValidationException>(() =>
            FiscalArchiveGuards.ValidateRetainUntilFormula(fye, new DateOnly(2035, 12, 31), 10));
    }

    [Fact]
    public void MarkExportCompleted_IsIdempotent_KeepsFirstTimestamp()
    {
        var storeId = Guid.NewGuid();
        var first = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
        var second = first.AddHours(3);
        var state = StoreOperationalPurgeState.CreatePending(
            storeId, first.AddDays(-91), first.AddDays(-1), first);
        state.MarkExportCompleted(first, first);
        state.MarkExportCompleted(second, second);
        Assert.Equal(first, state.ExportCompletedAt);
        Assert.Equal(first, state.UpdatedAt);
    }

    [Fact]
    public void StatusMachine_ArchiveThenPurge_HappyPath()
    {
        var now = DateTime.UtcNow;
        var storeId = Guid.NewGuid();
        var state = StoreOperationalPurgeState.CreatePending(storeId, now.AddDays(-91), now.AddDays(-1), now);
        state.MarkExportCompleted(now, now);
        state.BeginArchiving(now);
        Assert.Equal(OperationalPurgeStatus.Archiving, state.Status);
        state.MarkArchived("ArchiveVerify", "{}", now);
        Assert.Equal(OperationalPurgeStatus.Archived, state.Status);
        state.BeginPurging(now);
        state.MarkPurged("Complete", "{}", now);
        Assert.Equal(OperationalPurgeStatus.Purged, state.Status);
        Assert.True(state.IsAlreadyPurged);
    }

    [Fact]
    public void Audit_Rejects_Empty_Step_Or_Actor()
    {
        Assert.Throws<DomainValidationException>(() =>
            OperationalPurgeStepAudit.Create(Guid.NewGuid(), " ", null, DateTime.UtcNow, "job", Guid.NewGuid(), true, null, true));
        Assert.Throws<DomainValidationException>(() =>
            OperationalPurgeStepAudit.Create(Guid.NewGuid(), "GateCheck", null, DateTime.UtcNow, " ", Guid.NewGuid(), true, null, true));
    }
}

public class OperationalPurgeAuthorizationTests
{
    [Fact]
    public void CreateForTestsOrOutOfBand_ExpiresAt_IsApprovedAtPlus24h()
    {
        var approved = new DateTime(2026, 10, 30, 12, 0, 0, DateTimeKind.Utc);
        var auth = OperationalPurgeAuthorization.CreateForTestsOrOutOfBand(
            Guid.NewGuid(), Guid.NewGuid(), approved, "decision-A");
        Assert.Equal(approved.AddHours(24), auth.ExpiresAt);
        Assert.True(auth.IsAvailable(approved.AddHours(23)));
        Assert.False(auth.IsAvailable(approved.AddHours(24)));
    }

    [Fact]
    public void Consume_IsSingleUse()
    {
        var approved = DateTime.UtcNow;
        var auth = OperationalPurgeAuthorization.CreateForTestsOrOutOfBand(
            Guid.NewGuid(), Guid.NewGuid(), approved, "once");
        var runId = Guid.NewGuid();
        auth.Consume(runId, approved.AddMinutes(1));
        Assert.Equal(runId, auth.RunId);
        Assert.Throws<DomainValidationException>(() => auth.Consume(Guid.NewGuid(), approved.AddMinutes(2)));
    }
}
