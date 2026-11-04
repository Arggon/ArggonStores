using System.Xml;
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
    public void CreateReaderSettings_ProhibitDtd()
    {
        var settings = ArcaXmlSanitizer.CreateReaderSettings();
        Assert.Equal(DtdProcessing.Prohibit, settings.DtdProcessing);
        // XmlResolver set-only on this TFM; XXE test covers null-resolver behavior.
    }

    [Fact]
    public void SanitizeForStore_NullOrWhitespace_ReturnsNull()
    {
        Assert.Null(ArcaXmlSanitizer.SanitizeForStore(null));
        Assert.Null(ArcaXmlSanitizer.SanitizeForStore("  "));
    }
}
