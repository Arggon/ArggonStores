using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

/// <summary>#974 Unknown-state domain guards (invoice + credit note).</summary>
public class PlatformSubscriptionInvoiceUnknown974Tests
{
    private static (DateOnly fyEnd, DateOnly retain, DateTime now) ArchiveClock()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        return (fyEnd, FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10), now);
    }

    private static PlatformSubscriptionInvoice NewInvoice(DateTime now, DateOnly fyEnd, DateOnly retain)
    {
        return PlatformSubscriptionInvoice.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "pay-unknown-1", Guid.NewGuid(), "Homologacion",
            "80", "20111111112", "Receiver", "Monotributo", 100m,
            "ManualComprobantesEnLinea", fyEnd, retain, now);
    }

    private static PlatformSubscriptionCreditNote NewCreditNote(
        Guid invoiceId, DateTime now, DateOnly fyEnd, DateOnly retain)
    {
        return PlatformSubscriptionCreditNote.CreatePending(
            Guid.NewGuid(), invoiceId, Guid.NewGuid(), "Homologacion",
            PlatformSubscriptionCreditNoteReason.Refund, 40m,
            "ManualComprobantesEnLinea", fyEnd, retain, now);
    }

    [Fact]
    public void MarkUnknown_FromRequesting_KeepsCbteNro()
    {
        var (fyEnd, retain, now) = ArchiveClock();
        var inv = NewInvoice(now, fyEnd, retain);
        inv.AssignNumber(11, 1, 42, now);
        inv.MarkUnknown("wsfe-timeout", now);

        Assert.Equal(PlatformSubscriptionInvoiceStatus.Unknown, inv.Status);
        Assert.Equal(42L, inv.CbteNro);
    }

    [Fact]
    public void MarkUnknown_WithoutNumber_Throws()
    {
        var (fyEnd, retain, now) = ArchiveClock();
        var inv = NewInvoice(now, fyEnd, retain);
        // Force Requesting without going through AssignNumber is not possible; AssignNumber sets number.
        inv.AssignNumber(11, 1, 42, now);
        // Simulate illegal state via Reject then cannot MarkUnknown from Rejected
        inv.MarkRejected("R", "clear-r", now);
        var ex = Assert.Throws<DomainValidationException>(() => inv.MarkUnknown("x", now));
        Assert.Contains("Requesting", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unknown_AuthorizeOrReject_RequiresConsult()
    {
        var (fyEnd, retain, now) = ArchiveClock();
        var inv = NewInvoice(now, fyEnd, retain);
        inv.AssignNumber(11, 1, 42, now);
        inv.MarkUnknown("timeout", now);

        var authEx = Assert.Throws<DomainValidationException>(() =>
            inv.MarkAuthorized("CAE", DateOnly.FromDateTime(now.AddDays(5)), DateOnly.FromDateTime(now), null, null, now));
        Assert.Contains("FECompConsultar", authEx.Message, StringComparison.OrdinalIgnoreCase);

        var rejEx = Assert.Throws<DomainValidationException>(() => inv.MarkRejected("?", "never", now));
        Assert.Contains("FECompConsultar", rejEx.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unknown_AfterConsult_AuthorizeSucceeds()
    {
        var (fyEnd, retain, now) = ArchiveClock();
        var inv = NewInvoice(now, fyEnd, retain);
        inv.AssignNumber(11, 1, 42, now);
        inv.MarkUnknown("timeout", now);
        inv.RecordFeCompConsultar("<consultar-ok/>", now);
        inv.MarkAuthorized(
            "CAE-OK", DateOnly.FromDateTime(now.AddDays(5)), DateOnly.FromDateTime(now),
            "{}", "https://qr", now, arcaResponseXml: "<a/>");

        Assert.Equal(PlatformSubscriptionInvoiceStatus.Authorized, inv.Status);
        Assert.Equal(42L, inv.CbteNro);
        Assert.Contains("consultar-ok", inv.LastConsultResponseXml!, StringComparison.Ordinal);
        Assert.NotNull(inv.LastConsultedAt);
    }

    [Fact]
    public void Unknown_AfterConsult_NeverReceived_ReleasesCbteNro()
    {
        var (fyEnd, retain, now) = ArchiveClock();
        var inv = NewInvoice(now, fyEnd, retain);
        inv.AssignNumber(11, 1, 99, now);
        inv.MarkUnknown("timeout", now);
        inv.RecordFeCompConsultar("<consultar-not-found/>", now);
        inv.MarkRejected("never-received", "arca never saw it", now);

        Assert.Equal(PlatformSubscriptionInvoiceStatus.Rejected, inv.Status);
        Assert.Null(inv.CbteNro); // Gonzalo M1 / A5 gap-free: release for re-issue
    }

    [Fact]
    public void ClearRejected_StillReleasesCbteNro()
    {
        var (fyEnd, retain, now) = ArchiveClock();
        var inv = NewInvoice(now, fyEnd, retain);
        inv.AssignNumber(11, 1, 7, now);
        inv.MarkRejected("R", "clear reject", now);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.Rejected, inv.Status);
        Assert.Null(inv.CbteNro);
    }

    [Fact]
    public void CreditNote_UnknownFlow_MirrorsInvoice()
    {
        var (fyEnd, retain, now) = ArchiveClock();
        var nc = NewCreditNote(Guid.NewGuid(), now, fyEnd, retain);
        nc.AssignNumber(13, 1, 55, now);
        nc.MarkUnknown("nc-timeout", now);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.Unknown, nc.Status);
        Assert.Equal(55L, nc.CbteNro);

        var ex = Assert.Throws<DomainValidationException>(() =>
            nc.MarkRejected("x", "y", now));
        Assert.Contains("FECompConsultar", ex.Message, StringComparison.OrdinalIgnoreCase);

        nc.RecordFeCompConsultar("<nc-consult/>", now);
        nc.MarkRejected("never", "release", now);
        Assert.Equal(PlatformSubscriptionInvoiceStatus.Rejected, nc.Status);
        Assert.Null(nc.CbteNro);
    }

    [Fact]
    public void Attempt_Create_RequiresPositiveCbteNroAndIds()
    {
        var now = DateTime.UtcNow;
        var storeId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var key = PlatformSubscriptionInvoiceAttempt.BuildAttemptKey(42, "consult", 1);
        var attempt = PlatformSubscriptionInvoiceAttempt.Create(
            storeId, invoiceId, key, 42,
            PlatformSubscriptionInvoiceAttemptOutcome.NeverReceivedReleased,
            PlatformSubscriptionInvoiceAttemptReason.NeverReceived,
            fyEnd, retain, now,
            consultResponseXml: "<root><Token>SECRET</Token><ok/></root>");
        Assert.Equal(42L, attempt.AttemptedCbteNro);
        Assert.Equal(key, attempt.AttemptKey);
        Assert.Equal(PlatformSubscriptionInvoiceAttemptOutcome.NeverReceivedReleased, attempt.Outcome);
        Assert.Equal(PlatformSubscriptionInvoiceAttemptReason.NeverReceived, attempt.ReasonCode);
        Assert.DoesNotContain("SECRET", attempt.ConsultResponseXml!, StringComparison.Ordinal);
        Assert.Contains("ok", attempt.ConsultResponseXml!, StringComparison.Ordinal);

        Assert.Throws<DomainValidationException>(() =>
            PlatformSubscriptionInvoiceAttempt.Create(
                Guid.Empty, invoiceId, key, 1, PlatformSubscriptionInvoiceAttemptOutcome.ConsultFailed,
                PlatformSubscriptionInvoiceAttemptReason.ConsultFailed, fyEnd, retain, now));
        Assert.Throws<DomainValidationException>(() =>
            PlatformSubscriptionInvoiceAttempt.Create(
                storeId, Guid.Empty, key, 1, PlatformSubscriptionInvoiceAttemptOutcome.ConsultFailed,
                PlatformSubscriptionInvoiceAttemptReason.ConsultFailed, fyEnd, retain, now));
        Assert.Throws<DomainValidationException>(() =>
            PlatformSubscriptionInvoiceAttempt.Create(
                storeId, invoiceId, key, 0, PlatformSubscriptionInvoiceAttemptOutcome.ConsultFailed,
                PlatformSubscriptionInvoiceAttemptReason.ConsultFailed, fyEnd, retain, now));
        Assert.Throws<DomainValidationException>(() =>
            PlatformSubscriptionInvoiceAttempt.Create(
                storeId, invoiceId, " ", 1, PlatformSubscriptionInvoiceAttemptOutcome.ConsultFailed,
                PlatformSubscriptionInvoiceAttemptReason.ConsultFailed, fyEnd, retain, now));
    }
}
