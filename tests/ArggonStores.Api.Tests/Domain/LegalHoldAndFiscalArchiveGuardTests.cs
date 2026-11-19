using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

/// <summary>#1003a Security P2 / Reviewer L1–L2: clear attribution + archive timing guards.</summary>
public class LegalHoldAndFiscalArchiveGuardTests
{
    private static Store NewStore(DateTime now) =>
        new(Guid.NewGuid(), "S", "A", null, null, null, null, null, null, $"s-{Guid.NewGuid():N}"[..16], now);

    [Fact]
    public void ClearLegalHold_RequiresActorAndReason_KeepsSetProvenance()
    {
        var now = DateTime.UtcNow;
        var store = NewStore(now);
        var setBy = Guid.NewGuid();
        var setEvt = store.SetLegalHold(LegalHoldReasonCode.Litigation, setBy, now);
        Assert.Equal(LegalHoldAction.Set, setEvt.Action);

        Assert.Throws<DomainValidationException>(() => store.ClearLegalHold(Guid.Empty, "ok", now));
        Assert.Throws<DomainValidationException>(() => store.ClearLegalHold(Guid.NewGuid(), " ", now));
        Assert.Throws<DomainValidationException>(() => store.ClearLegalHold(Guid.NewGuid(), new string('x', 129), now));

        var clearedBy = Guid.NewGuid();
        var clearEvt = store.ClearLegalHold(clearedBy, "resolved", now.AddMinutes(1));
        Assert.False(store.LegalHold);
        Assert.Equal(setBy, store.LegalHoldSetBy);
        Assert.Equal(LegalHoldReasonCode.Litigation, store.LegalHoldReasonCode);
        Assert.Equal(clearedBy, store.LegalHoldClearedBy);
        Assert.Equal("resolved", store.LegalHoldClearReason);
        Assert.Equal(LegalHoldAction.Cleared, clearEvt.Action);
        Assert.Equal(clearedBy, clearEvt.Actor);
    }

    [Fact]
    public void SetLegalHold_AfterClear_OverwritesSet_AndResetsCleared()
    {
        var now = DateTime.UtcNow;
        var store = NewStore(now);
        store.SetLegalHold(LegalHoldReasonCode.Litigation, Guid.NewGuid(), now);
        store.ClearLegalHold(Guid.NewGuid(), "done", now.AddMinutes(1));
        var setBy2 = Guid.NewGuid();
        store.SetLegalHold(LegalHoldReasonCode.RegulatoryRequest, setBy2, now.AddMinutes(2));
        Assert.True(store.LegalHold);
        Assert.Equal(setBy2, store.LegalHoldSetBy);
        Assert.Equal(LegalHoldReasonCode.RegulatoryRequest, store.LegalHoldReasonCode);
        Assert.Null(store.LegalHoldClearedBy);
        Assert.Null(store.LegalHoldClearedAt);
        Assert.Null(store.LegalHoldClearReason);
    }

    [Fact]
    public void ClearLegalHold_WhenNotOnHold_Throws()
    {
        var now = DateTime.UtcNow;
        var store = NewStore(now);
        Assert.Throws<DomainValidationException>(() => store.ClearLegalHold(Guid.NewGuid(), "n/a", now));
    }

    [Fact]
    public void FiscalArchiveGuards_RejectEarlyRetainUntil_AndFutureSource()
    {
        var fye = new DateOnly(2026, 12, 31);
        var archived = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        Assert.Throws<DomainValidationException>(() =>
            FiscalArchiveGuards.ValidateTiming(fye, new DateOnly(2026, 12, 30), archived.AddDays(-1), archived));
        Assert.Throws<DomainValidationException>(() =>
            FiscalArchiveGuards.ValidateTiming(fye, new DateOnly(2036, 12, 31), archived.AddDays(1), archived));
        FiscalArchiveGuards.ValidateTiming(fye, new DateOnly(2036, 12, 31), archived.AddDays(-1), archived);
    }
}
