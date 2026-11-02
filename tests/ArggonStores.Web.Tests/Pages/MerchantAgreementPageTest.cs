using ArggonStores.Shared.Store;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Pages.Public;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// /acuerdo chrome: draft banner + user-facing date from agreement-versions;
/// chrome never shows the raw version id (agreement body may still contain it).
/// </summary>
public class MerchantAgreementPageTest : BunitContext
{
    private readonly Mock<IStoreCrudService> _stores = new();

    public MerchantAgreementPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(_stores.Object);
    }

    private static MerchantAgreementCurrentVersionsDto Versions(string termsVersion) => new()
    {
        TermsVersion = termsVersion,
        DpaVersion = termsVersion,
        Locale = "es-AR",
        TermsSha256 = new string('a', 64),
        DpaSha256 = new string('b', 64),
        CheckboxLabelVersion = "1",
    };

    private static string InfoChrome(IRenderedComponent<MerchantAgreement> cut) =>
        cut.Find("section.max-w-4xl > div.rounded-3xl").TextContent;

    [Fact]
    public void Draft_ShowsExactBanner_AndDatedBorrador_HidesRawIdInChrome()
    {
        _stores.Setup(s => s.GetAgreementVersionsAsync("es-AR", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Versions("2026-11-02-draft-3"));

        var cut = Render<MerchantAgreement>();
        cut.WaitForAssertion(() => Assert.Contains("Versión del 02/11/2026 (borrador)", InfoChrome(cut)));

        var chrome = InfoChrome(cut);
        Assert.Contains(
            "Borrador. Este Acuerdo con el Comercio está en revisión y todavía no está vigente. Publicaremos la versión definitiva en esta página y te avisaremos por correo electrónico antes de que entre en vigencia.",
            chrome);
        Assert.DoesNotContain("2026-11-02-draft-3", chrome);
        Assert.DoesNotContain("Gonzalo", chrome);
        Assert.DoesNotContain("docs/es-AR/legal", chrome);
        Assert.DoesNotContain("Vigente desde", chrome);
        Assert.Contains("href=\"/dpa\"", cut.Markup);
        Assert.Contains("href=\"/terms\"", cut.Markup);
    }

    [Fact]
    public void Final_HidesDraftBanner_ShowsVigenteDesde_HidesRawIdInChrome()
    {
        _stores.Setup(s => s.GetAgreementVersionsAsync("es-AR", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Versions("2026-11-15"));

        var cut = Render<MerchantAgreement>();
        cut.WaitForAssertion(() => Assert.Contains("Vigente desde 15/11/2026", InfoChrome(cut)));

        var chrome = InfoChrome(cut);
        Assert.DoesNotContain("todavía no está vigente", chrome);
        Assert.DoesNotContain("(borrador)", chrome);
        Assert.DoesNotContain("2026-11-15", chrome);
        Assert.DoesNotContain("Gonzalo", chrome);
    }

    [Fact]
    public void EmbeddedBody_HasNoIssueTodosOrCodeNames()
    {
        var body = MerchantAgreement.ReadEmbeddedAgreement();
        Assert.False(string.IsNullOrWhiteSpace(body));
        Assert.DoesNotContain("#1064", body);
        Assert.DoesNotContain("#739", body);
        Assert.DoesNotContain("TODO", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("MerchantAgreementDocument", body);
        Assert.DoesNotContain("Evidencia en código", body);
        Assert.DoesNotContain("Gonzalo", body);
    }
}
