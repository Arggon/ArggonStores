using System.Net;
using ArggonStores.Application.Billing.Constancia;

namespace ArggonStores.Tests.Billing.Constancia;

/// <summary>
/// Security #1215 P2: MarkdownLiteToHtml must not emit actionable hrefs for
/// javascript:/data:/vbscript: (incl. mixed-case and entity-encoded variants).
/// </summary>
public class MarkdownLiteToHtmlHrefAllowlistTests
{
    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JAVASCRIPT:alert(1)")]
    [InlineData("JaVaScRiPt:alert(1)")]
    [InlineData("javascript&#58;alert(1)")]
    [InlineData("javascript&#x3a;alert(1)")]
    [InlineData("JAVASCRIPT&#58;alert(1)")]
    [InlineData("data:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg==")]
    [InlineData("DATA:text/html,<script>alert(1)</script>")]
    [InlineData("data&#58;text/html,x")]
    [InlineData("vbscript:msgbox(1)")]
    [InlineData("VBScript:msgbox(1)")]
    [InlineData("vbscript&#58;msgbox(1)")]
    [InlineData("//evil.example/path")]
    [InlineData("/app/billing/subscription")]
    [InlineData("http://evil.example \" onclick=alert(1)")]
    public void DangerousOrNonHttpHref_BecomesPlainText_NotAnchor(string href)
    {
        var md = $"Click [here]({href}) please";
        var html = AcuseEmailComposer.MarkdownLiteToHtml(md);

        Assert.DoesNotContain("<a ", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("here", html, StringComparison.Ordinal); // label survives as plain text
        Assert.False(AcuseEmailComposer.IsSafeHttpOrHttpsHref(WebUtility.HtmlDecode(href)));
    }

    [Theory]
    [InlineData("https://app.example/app/billing/subscription")]
    [InlineData("http://localhost:5173/app/billing/subscription")]
    [InlineData("HTTPS://APP.EXAMPLE/path")]
    public void HttpHttpsHref_EmitsSafeAnchor(string href)
    {
        var md = $"Ver [Mi suscripción]({href}).";
        var html = AcuseEmailComposer.MarkdownLiteToHtml(md);

        Assert.Contains("<a href=", html, StringComparison.Ordinal);
        Assert.Contains(WebUtility.HtmlEncode(href), html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
        Assert.True(AcuseEmailComposer.IsSafeHttpOrHttpsHref(href));
    }

    [Fact]
    public void StoreNameMarkdownLink_SanitizedBeforeRender_CannotFormHref()
    {
        // Defense in depth: sanitizer strips []() so even a raw body path is safer;
        // MarkdownLite must still refuse javascript: if it somehow appears.
        var forged = "[xss](javascript:alert(1))";
        var sanitized = ArggonStores.Domain.Billing.StoreNameSanitizer.ForDocument(forged);
        Assert.DoesNotContain('[', sanitized);
        Assert.DoesNotContain(']', sanitized);
        Assert.DoesNotContain('(', sanitized);
        Assert.DoesNotContain(')', sanitized);
        Assert.Equal("xssjavascript:alert1", sanitized);

        var body = $"# Constancia\n\nComercio: {sanitized}\n\n[ok](https://example.com/x)";
        var html = AcuseEmailComposer.MarkdownLiteToHtml(body);
        Assert.DoesNotContain("href=\"javascript:", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<a href=\"https://example.com/x\">", html, StringComparison.Ordinal);
        Assert.Contains("xssjavascript:alert1", html, StringComparison.Ordinal);
    }

    [Fact]
    public void ContentBodyWithJavascriptMarkdownLink_ContentHtmlHasNoHref()
    {
        // Mirrors SubscriptionConstanciaQueries → ContentHtml used as MarkupString.
        var contentBody = """
            # Constancia de Baja

            Comercio: [x](javascript:alert(1))

            Más: [y](data:text/html,hi) y [z](vbscript:msgbox(1))
            """;
        var html = AcuseEmailComposer.MarkdownLiteToHtml(contentBody);
        Assert.DoesNotContain("href=", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<a ", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("x", html, StringComparison.Ordinal);
        Assert.Contains("y", html, StringComparison.Ordinal);
        Assert.Contains("z", html, StringComparison.Ordinal);
    }
}
