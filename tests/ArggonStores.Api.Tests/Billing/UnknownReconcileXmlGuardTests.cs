using System.Xml;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Billing;

public class UnknownReconcileXmlGuardTests
{
    [Fact]
    public void SanitizeOrRecordFailure_ValidXml_ReturnsSanitized()
    {
        var result = UnknownReconcileXmlGuard.SanitizeOrRecordFailure(
            "<FECompConsultarResponse><Result>OK</Result></FECompConsultarResponse>",
            NullLogger.Instance,
            "invoice:test");
        Assert.False(result.Unparseable);
        Assert.Null(result.FailureReason);
        Assert.Contains("FECompConsultarResponse", result.SanitizedXml!, StringComparison.Ordinal);
    }

    [Fact]
    public void SanitizeOrRecordFailure_TruncatedBody_RecordsSafeFailure()
    {
        var result = UnknownReconcileXmlGuard.SanitizeOrRecordFailure(
            "<root><unclosed>",
            NullLogger.Instance,
            "invoice:truncated");
        Assert.True(result.Unparseable);
        Assert.Null(result.SanitizedXml);
        Assert.Equal(PlatformSubscriptionInvoiceAttemptReason.WsfeUnparseable, result.FailureReason);
    }

    [Fact]
    public void SanitizeOrRecordFailure_DtdInput_RecordsSafeFailure()
    {
        var dtd = """<?xml version="1.0"?><!DOCTYPE foo [ <!ENTITY xxe SYSTEM "file:///etc/passwd"> ]><root>&xxe;</root>""";
        var result = UnknownReconcileXmlGuard.SanitizeOrRecordFailure(dtd, NullLogger.Instance, "invoice:dtd");
        Assert.True(result.Unparseable);
        Assert.Null(result.SanitizedXml);
        Assert.Equal(PlatformSubscriptionInvoiceAttemptReason.WsfeUnparseable, result.FailureReason);
    }

    [Fact]
    public void SanitizeOrRecordFailure_ResidualToken_Propagates()
    {
        Assert.ThrowsAny<XmlException>(() =>
            UnknownReconcileXmlGuard.SanitizeOrRecordFailure(
                "<root>&lt;Token&gt;SECRET&lt;/Token&gt;</root>",
                NullLogger.Instance,
                "invoice:secret"));
    }
}
