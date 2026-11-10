using System.Xml;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Domain.Fiscal;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Tests.Billing.Invoicing;

public class ArcaAuthorizeXmlArchiveTests
{
    private readonly ListLogger _logger = new();
    private readonly Guid _invoiceId = Guid.Parse("974f0001-0000-4000-8000-000000000001");

    [Fact]
    public void ClassifySanitizeFailure_MapsSanitizerExceptionsToRealReasons()
    {
        var residual = "<root><Note>&lt;Token&gt;SECRET&lt;/Token&gt;</Note></root>";
        var residualEx = Assert.ThrowsAny<XmlException>(() => ArcaXmlSanitizer.SanitizeForStore(residual));
        Assert.Equal(ArcaAuthorizeXmlArchive.ReasonResidualTokenSign, ArcaAuthorizeXmlArchive.ClassifySanitizeFailure(residualEx));

        var oversized = "<root>" + new string('a', ArcaXmlSanitizer.MaxUtf8Bytes) + "</root>";
        var oversizedEx = Assert.ThrowsAny<XmlException>(() => ArcaXmlSanitizer.SanitizeForStore(oversized));
        Assert.Equal(ArcaAuthorizeXmlArchive.ReasonOversized, ArcaAuthorizeXmlArchive.ClassifySanitizeFailure(oversizedEx));

        var pi = """<?xml version="1.0"?><?foo bar?><root/>""";
        var piEx = Assert.ThrowsAny<XmlException>(() => ArcaXmlSanitizer.SanitizeForStore(pi));
        Assert.Equal(ArcaAuthorizeXmlArchive.ReasonProcessingInstruction, ArcaAuthorizeXmlArchive.ClassifySanitizeFailure(piEx));

        var dtd = """<!DOCTYPE foo [<!ENTITY xxe SYSTEM "file:///etc/passwd">]><root/>""";
        var dtdEx = Assert.ThrowsAny<XmlException>(() => ArcaXmlSanitizer.SanitizeForStore(dtd));
        Assert.Equal(ArcaAuthorizeXmlArchive.ReasonDtdProhibited, ArcaAuthorizeXmlArchive.ClassifySanitizeFailure(dtdEx));

        var malformed = "<root";
        var malformedEx = Assert.ThrowsAny<XmlException>(() => ArcaXmlSanitizer.SanitizeForStore(malformed));
        Assert.Equal(ArcaAuthorizeXmlArchive.ReasonMalformed, ArcaAuthorizeXmlArchive.ClassifySanitizeFailure(malformedEx));
    }

    [Fact]
    public void SanitizeForAuthorizeArchive_ResidualToken_UsesResidualReason_AndOmitsSecret()
    {
        var raw = "<root><Note>&lt;Token&gt;SECRET&lt;/Token&gt;</Note></root>";
        var result = ArcaAuthorizeXmlArchive.SanitizeForAuthorizeArchive(raw, _logger, "ArcaResponseXml", _invoiceId);

        Assert.True(result.ScrubFailed);
        Assert.Null(result.SanitizedXml);
        Assert.Contains(ArcaAuthorizeXmlArchive.ReasonResidualTokenSign, result.AuditMarker, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET", result.AuditMarker, StringComparison.Ordinal);
        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Error && e.Message.Contains(ArcaAuthorizeXmlArchive.ReasonResidualTokenSign, StringComparison.Ordinal));
        Assert.DoesNotContain(_logger.Entries, e => e.Message.Contains("SECRET", StringComparison.Ordinal));
    }

    [Fact]
    public void SanitizeForAuthorizeArchive_DoctypeRequest_IsDtdProhibited_NotResidualTokenSign()
    {
        var raw = """<!DOCTYPE foo [<!ENTITY xxe SYSTEM "file:///etc/passwd">]><FECAESolicitar><CbteTipo>11</CbteTipo></FECAESolicitar>""";
        var result = ArcaAuthorizeXmlArchive.SanitizeForAuthorizeArchive(raw, _logger, "ArcaRequestXml", _invoiceId);

        Assert.True(result.ScrubFailed);
        Assert.Null(result.SanitizedXml);
        Assert.Contains(ArcaAuthorizeXmlArchive.ReasonDtdProhibited, result.AuditMarker, StringComparison.Ordinal);
        Assert.DoesNotContain(ArcaAuthorizeXmlArchive.ReasonResidualTokenSign, result.AuditMarker, StringComparison.Ordinal);
    }

    private sealed class ListLogger : ILogger
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
