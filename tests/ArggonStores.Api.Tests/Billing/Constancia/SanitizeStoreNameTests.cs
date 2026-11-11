using ArggonStores.Application.Billing.Constancia;

namespace ArggonStores.Tests.Billing.Constancia;

public class SanitizeStoreNameTests
{
    [Fact]
    public void StripsCrLfControls_AndCapsLength()
    {
        var raw = "Tienda\r\nEvil=1\0\tName" + new string('x', 200);
        var clean = PlaceholderConstanciaTemplateRenderer.SanitizeStoreName(raw);
        Assert.DoesNotContain('\n', clean);
        Assert.DoesNotContain('\r', clean);
        Assert.DoesNotContain('\0', clean);
        Assert.True(clean.Length <= PlaceholderConstanciaTemplateRenderer.StoreNameRenderMaxLength);
        Assert.StartsWith("Tienda", clean, StringComparison.Ordinal);
    }

    [Fact]
    public void StripsMarkdownLinkMetacharacters()
    {
        var raw = "Tienda [x](javascript:alert(1)) **bold**";
        var clean = PlaceholderConstanciaTemplateRenderer.SanitizeStoreName(raw);
        Assert.DoesNotContain('[', clean);
        Assert.DoesNotContain(']', clean);
        Assert.DoesNotContain('(', clean);
        Assert.DoesNotContain(')', clean);
        Assert.DoesNotContain('*', clean);
        Assert.Equal("Tienda xjavascript:alert1 bold", clean);
    }
}
