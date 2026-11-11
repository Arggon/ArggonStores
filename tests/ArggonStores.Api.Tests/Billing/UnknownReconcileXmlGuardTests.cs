using System.Xml;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Billing;

public class UnknownReconcileXmlGuardTests
{
    private const string Dtd =
        """<?xml version="1.0"?><!DOCTYPE foo [ <!ENTITY xxe SYSTEM "file:///etc/passwd"> ]><root>&xxe;</root>""";

    [Fact]
    public void SanitizeOrKeepPrevious_ValidXml_ReturnsSanitized()
    {
        var result = UnknownReconcileXmlGuard.SanitizeOrKeepPrevious(
            "<FECompConsultarResponse><Result>OK</Result></FECompConsultarResponse>",
            previousXml: "<old/>",
            NullLogger.Instance,
            "invoice:test");
        Assert.False(result.Unparseable);
        Assert.False(result.KeptPrevious);
        Assert.Null(result.FailureReason);
        Assert.Contains("FECompConsultarResponse", result.SanitizedXml!, StringComparison.Ordinal);
    }

    [Fact]
    public void SanitizeOrKeepPrevious_TruncatedBody_KeepsPreviousXml()
    {
        var result = UnknownReconcileXmlGuard.SanitizeOrKeepPrevious(
            "<root><unclosed>",
            previousXml: "<consultar-ok/>",
            NullLogger.Instance,
            "invoice:truncated");
        Assert.True(result.Unparseable);
        Assert.True(result.KeptPrevious);
        Assert.Equal("<consultar-ok/>", result.SanitizedXml);
        Assert.Equal(PlatformSubscriptionInvoiceAttemptReason.WsfeUnparseable, result.FailureReason);
    }

    [Fact]
    public void SanitizeOrKeepPrevious_DtdInput_KeepsPreviousXml()
    {
        var result = UnknownReconcileXmlGuard.SanitizeOrKeepPrevious(
            Dtd,
            previousXml: "<consultar-ok/>",
            NullLogger.Instance,
            "invoice:dtd");
        Assert.True(result.Unparseable);
        Assert.True(result.KeptPrevious);
        Assert.Equal("<consultar-ok/>", result.SanitizedXml);
        Assert.Equal(PlatformSubscriptionInvoiceAttemptReason.WsfeUnparseable, result.FailureReason);
    }

    [Fact]
    public void SanitizeOrKeepPrevious_ResidualToken_Propagates()
    {
        Assert.ThrowsAny<XmlException>(() =>
            UnknownReconcileXmlGuard.SanitizeOrKeepPrevious(
                "<root>&lt;Token&gt;SECRET&lt;/Token&gt;</root>",
                previousXml: "<consultar-ok/>",
                NullLogger.Instance,
                "invoice:secret"));
    }

    [Fact]
    public void SanitizeOrRecordFailure_IsRemoved()
    {
        Assert.Null(typeof(UnknownReconcileXmlGuard).GetMethod("SanitizeOrRecordFailure"));
    }

    // ---- Worker path (#1186): RecordConsult reads the entity's current XML as "previous". ----

    private static PlatformSubscriptionInvoice UnknownInvoice(DateTime now)
    {
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var inv = PlatformSubscriptionInvoice.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "pay-1186", Guid.NewGuid(), "Homologacion",
            "80", "20111111112", "Receiver", "Monotributo", 100m,
            "ManualComprobantesEnLinea", fyEnd, FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10), now);
        inv.AssignNumber(11, 1, 42, now);
        inv.MarkUnknown("wsfe-timeout", now);
        return inv;
    }

    private static PlatformSubscriptionCreditNote UnknownCreditNote(DateTime now)
    {
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var nc = PlatformSubscriptionCreditNote.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Homologacion",
            PlatformSubscriptionCreditNoteReason.Refund, 40m,
            "ManualComprobantesEnLinea", fyEnd, FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10), now);
        nc.AssignNumber(13, 1, 55, now);
        nc.MarkUnknown("nc-timeout", now);
        return nc;
    }

    [Fact]
    public void RecordConsult_Invoice_ValidXml_IsRecorded()
    {
        var now = DateTime.UtcNow;
        var inv = UnknownInvoice(now);

        var result = UnknownReconcileXmlGuard.RecordConsult(inv, "<consultar-ok/>", NullLogger.Instance, now);

        Assert.False(result.Unparseable);
        Assert.Null(result.FailureReason);
        Assert.Contains("consultar-ok", inv.LastConsultResponseXml!, StringComparison.Ordinal);
        Assert.NotNull(inv.LastConsultedAt);
    }

    [Theory]
    [InlineData("<root><unclosed>")]
    [InlineData(Dtd)]
    public void RecordConsult_Invoice_Malformed_KeepsPreviousXml(string bad)
    {
        var now = DateTime.UtcNow;
        var inv = UnknownInvoice(now);
        UnknownReconcileXmlGuard.RecordConsult(inv, "<consultar-ok/>", NullLogger.Instance, now);
        var previous = inv.LastConsultResponseXml;

        var later = now.AddMinutes(5);
        var result = UnknownReconcileXmlGuard.RecordConsult(inv, bad, NullLogger.Instance, later);

        Assert.True(result.KeptPrevious);
        Assert.Equal(PlatformSubscriptionInvoiceAttemptReason.WsfeUnparseable, result.FailureReason);
        Assert.Equal(previous, inv.LastConsultResponseXml);
        Assert.Equal(later, inv.LastConsultedAt);
    }

    [Fact]
    public void RecordConsult_Invoice_ProcessingInstruction_FailsClosedAndKeepsPreviousXml()
    {
        var now = DateTime.UtcNow;
        var inv = UnknownInvoice(now);
        UnknownReconcileXmlGuard.RecordConsult(inv, "<consultar-ok/>", NullLogger.Instance, now);
        var previous = inv.LastConsultResponseXml;

        Assert.ThrowsAny<XmlException>(() =>
            UnknownReconcileXmlGuard.RecordConsult(inv, "<root><?evil data?></root>", NullLogger.Instance, now));
        Assert.Equal(previous, inv.LastConsultResponseXml);
    }

    [Fact]
    public void RecordConsult_CreditNote_ValidThenMalformed_KeepsPreviousXml()
    {
        var now = DateTime.UtcNow;
        var nc = UnknownCreditNote(now);

        var ok = UnknownReconcileXmlGuard.RecordConsult(nc, "<nc-consult/>", NullLogger.Instance, now);
        Assert.False(ok.Unparseable);
        Assert.Contains("nc-consult", nc.LastConsultResponseXml!, StringComparison.Ordinal);
        var previous = nc.LastConsultResponseXml;

        var bad = UnknownReconcileXmlGuard.RecordConsult(nc, Dtd, NullLogger.Instance, now);
        Assert.True(bad.KeptPrevious);
        Assert.Equal(PlatformSubscriptionInvoiceAttemptReason.WsfeUnparseable, bad.FailureReason);
        Assert.Equal(previous, nc.LastConsultResponseXml);
    }
}
