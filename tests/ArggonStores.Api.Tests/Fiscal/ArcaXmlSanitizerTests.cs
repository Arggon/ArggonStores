using System.Text;
using System.Xml;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Fiscal;

namespace ArggonStores.Tests.Fiscal;

public class ArcaXmlSanitizerTests
{
    [Fact]
    public void SanitizeForStore_StripsTokenAndSign_PreservesPayload()
    {
        var input = """
            <soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/">
              <soap:Header>
                <wsaa:LoginTicket xmlns:wsaa="http://wsaa.example">
                  <Token>SECRET-TOKEN-VALUE</Token>
                  <Sign>SECRET-SIGN-VALUE</Sign>
                </wsaa:LoginTicket>
              </soap:Header>
              <soap:Body><FECompConsultarResponse><Result>OK</Result></FECompConsultarResponse></soap:Body>
            </soap:Envelope>
            """;

        var sanitized = ArcaXmlSanitizer.SanitizeForStore(input);
        Assert.NotNull(sanitized);
        Assert.False(ArcaXmlSanitizer.ContainsSecretTags(sanitized));
        Assert.DoesNotContain("SECRET-TOKEN-VALUE", sanitized, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET-SIGN-VALUE", sanitized, StringComparison.Ordinal);
        Assert.Contains("FECompConsultarResponse", sanitized, StringComparison.Ordinal);
        Assert.Contains("Result", sanitized, StringComparison.Ordinal);
    }

    [Fact]
    public void SanitizeForStore_XxeExternalEntity_IsRejected()
    {
        var xxe = """
            <?xml version="1.0"?>
            <!DOCTYPE foo [ <!ENTITY xxe SYSTEM "file:///etc/passwd"> ]>
            <root>&xxe;</root>
            """;
        Assert.ThrowsAny<XmlException>(() => ArcaXmlSanitizer.SanitizeForStore(xxe));
    }

    [Fact]
    public void SanitizeForStore_BillionLaughs_IsRejected()
    {
        var bomb = """
            <?xml version="1.0"?>
            <!DOCTYPE lolz [
              <!ENTITY lol "lol">
              <!ENTITY lol1 "&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;">
              <!ENTITY lol2 "&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;&lol1;">
              <!ENTITY lol3 "&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;">
            ]>
            <root>&lol3;</root>
            """;
        Assert.ThrowsAny<XmlException>(() => ArcaXmlSanitizer.SanitizeForStore(bomb));
    }

    [Fact]
    public void SanitizeForStore_OversizedDocument_IsRejected()
    {
        var big = "<root>" + new string('a', ArcaXmlSanitizer.MaxUtf8Bytes) + "</root>";
        Assert.True(Encoding.UTF8.GetByteCount(big) > ArcaXmlSanitizer.MaxUtf8Bytes);
        var ex = Assert.ThrowsAny<XmlException>(() => ArcaXmlSanitizer.SanitizeForStore(big));
        Assert.Contains("1 MiB", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SanitizeForStore_NamespacePrefixedTokenSign_AreStripped()
    {
        var input = """
            <root xmlns:wsaa="http://wsaa.example">
              <wsaa:Token>SECRET</wsaa:Token>
              <wsaa:Sign>SECRET</wsaa:Sign>
              <Body>ok</Body>
            </root>
            """;
        var sanitized = ArcaXmlSanitizer.SanitizeForStore(input)!;
        Assert.DoesNotContain("SECRET", sanitized, StringComparison.Ordinal);
        Assert.Contains("Body", sanitized, StringComparison.Ordinal);
    }

    [Fact]
    public void SanitizeForStore_LowercaseTokenSign_AreStripped()
    {
        var input = "<root><token>SECRET</token><sign>SECRET</sign><ok/></root>";
        var sanitized = ArcaXmlSanitizer.SanitizeForStore(input)!;
        Assert.DoesNotContain("SECRET", sanitized, StringComparison.Ordinal);
        Assert.Contains("ok", sanitized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SanitizeForStore_AttributeTokenSign_AreStripped()
    {
        var input = """<root Token="SECRET" Sign="SECRET"><ok/></root>""";
        var sanitized = ArcaXmlSanitizer.SanitizeForStore(input)!;
        Assert.DoesNotContain("SECRET", sanitized, StringComparison.Ordinal);
        Assert.DoesNotContain("Token=", sanitized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Sign=", sanitized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SanitizeForStore_CdataContainingTokenMarkup_FailsClosed()
    {
        var input = "<root><![CDATA[<Token>SECRET</Token>]]><ok/></root>";
        Assert.ThrowsAny<XmlException>(() => ArcaXmlSanitizer.SanitizeForStore(input));
    }

    [Fact]
    public void SanitizeForStore_EscapedTokenMarkupInText_FailsClosed()
    {
        var input = "<root>&lt;Token&gt;SECRET&lt;/Token&gt;<ok/></root>";
        Assert.ThrowsAny<XmlException>(() => ArcaXmlSanitizer.SanitizeForStore(input));
    }

    [Fact]
    public void CreateReaderSettings_ProhibitDtd_AndCapDocument()
    {
        var settings = ArcaXmlSanitizer.CreateReaderSettings();
        Assert.Equal(DtdProcessing.Prohibit, settings.DtdProcessing);
        Assert.Equal(ArcaXmlSanitizer.MaxUtf8Bytes, settings.MaxCharactersInDocument);
        Assert.Equal(0, settings.MaxCharactersFromEntities);
    }

    [Fact]
    public void SanitizeForStore_NullOrWhitespace_ReturnsNull()
    {
        Assert.Null(ArcaXmlSanitizer.SanitizeForStore(null));
        Assert.Null(ArcaXmlSanitizer.SanitizeForStore("  "));
    }

    [Fact]
    public void TrySanitizeForStore_Malformed_ReturnsFalse()
    {
        Assert.False(ArcaXmlSanitizer.TrySanitizeForStore("<root><unclosed>", out var sanitized));
        Assert.Null(sanitized);
    }

    [Fact]
    public void TrySanitizeForStore_ResidualSecrets_StillThrows()
    {
        // Escaped markup survives element strip and must fail closed (not soft-fail).
        Assert.ThrowsAny<XmlException>(() =>
            ArcaXmlSanitizer.TrySanitizeForStore("<root>&lt;Token&gt;x&lt;/Token&gt;</root>", out _));
    }

    [Fact]
    public void Domain_RecordFeCompConsultar_Malformed_KeepsPreviousXml()
    {
        var now = DateTime.UtcNow;
        var fyEnd = new DateOnly(now.Year, 12, 31);
        var retain = FiscalArchiveGuards.ComputeRetainUntil(fyEnd, 10);
        var inv = PlatformSubscriptionInvoice.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "pay-malformed-xml-test", Guid.NewGuid(), "Homologacion",
            "80", "20111111112", "R", "Monotributo", 10m,
            "ManualComprobantesEnLinea", fyEnd, retain, now);
        inv.AssignNumber(11, 1, 42, now);
        inv.MarkUnknown("timeout", now);
        inv.RecordFeCompConsultar("<ok/>", now);
        Assert.Contains("ok", inv.LastConsultResponseXml!, StringComparison.Ordinal);
        var previous = inv.LastConsultResponseXml;

        inv.RecordFeCompConsultar("<!DOCTYPE x [<!ENTITY y SYSTEM 'file:///etc/passwd'>]><x>&y;</x>", now);
        Assert.Equal(previous, inv.LastConsultResponseXml);
        Assert.NotNull(inv.LastConsultedAt);
    }

    [Fact]
    public void SanitizeForStore_ProcessingInstruction_FailsClosed()
    {
        Assert.ThrowsAny<XmlException>(() =>
            ArcaXmlSanitizer.SanitizeForStore("<?xi-include href='file:///etc/passwd'?><root/>"));
    }

    [Fact]
    public void SanitizeForStore_EscapedTokenInAttribute_FailsClosed()
    {
        Assert.ThrowsAny<XmlException>(() =>
            ArcaXmlSanitizer.SanitizeForStore("""<root note="&lt;Token&gt;x&lt;/Token&gt;"/>"""));
    }
}
