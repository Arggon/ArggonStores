using ArggonStores.Shared.Store;
using ArggonStores.Web.Pages.Public;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// /dpa chrome: draft banner + user-facing date from agreement-versions;
/// chrome never shows the raw version id (annex body may still contain it).
/// </summary>
public class DpaPageTest : BunitContext
{
    private readonly Mock<IStoreCrudService> _stores = new();

    public DpaPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(_stores.Object);
    }

    private static MerchantAgreementCurrentVersionsDto Versions(string dpaVersion) => new()
    {
        TermsVersion = dpaVersion,
        DpaVersion = dpaVersion,
        Locale = "es-AR",
        TermsSha256 = new string('a', 64),
        DpaSha256 = new string('b', 64),
        CheckboxLabelVersion = "1",
    };

    private static string InfoChrome(IRenderedComponent<Dpa> cut) =>
        cut.Find("section.max-w-4xl > div.rounded-3xl").TextContent;

    [Theory]
    [InlineData("2026-10-28-draft-744", true)]
    [InlineData("2026-10-28-DRAFT-1", true)]
    [InlineData("2026-11-01", false)]
    [InlineData("2026-11-01-v1", false)]
    public void IsDraftVersion_UsesDraftTokenInId(string id, bool expected) =>
        Assert.Equal(expected, Dpa.IsDraftVersion(id));

    [Fact]
    public void TryFormatVersionDate_ReadsLeadingYyyyMmDd()
    {
        Assert.True(Dpa.TryFormatVersionDate("2026-10-28-draft-744", out var label));
        Assert.Equal("28/10/2026", label);
    }

    [Fact]
    public void Draft_ShowsExactBanner_AndDatedBorrador_HidesRawIdInChrome()
    {
        _stores.Setup(s => s.GetAgreementVersionsAsync("es-AR", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Versions("2026-10-28-draft-744"));

        var cut = Render<Dpa>();
        cut.WaitForAssertion(() => Assert.Contains("Versión del 28/10/2026 (borrador)", InfoChrome(cut)));

        var chrome = InfoChrome(cut);
        Assert.Contains(
            "Borrador. Este Anexo A está en revisión y todavía no está vigente. Publicaremos la versión definitiva en esta página y te avisaremos por correo electrónico antes de que entre en vigencia.",
            chrome);
        Assert.DoesNotContain("2026-10-28-draft-744", chrome);
        Assert.DoesNotContain("Gonzalo", chrome);
        Assert.DoesNotContain("docs/es-AR/legal", chrome);
        Assert.DoesNotContain("Vigente desde", chrome);
        Assert.DoesNotContain("#", chrome);
    }

    [Fact]
    public void Final_HidesDraftBanner_ShowsVigenteDesde_HidesRawIdInChrome()
    {
        _stores.Setup(s => s.GetAgreementVersionsAsync("es-AR", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Versions("2026-11-15"));

        var cut = Render<Dpa>();
        cut.WaitForAssertion(() => Assert.Contains("Vigente desde 15/11/2026", InfoChrome(cut)));

        var chrome = InfoChrome(cut);
        Assert.DoesNotContain("todavía no está vigente", chrome);
        Assert.DoesNotContain("(borrador)", chrome);
        Assert.DoesNotContain("2026-11-15", chrome);
        Assert.DoesNotContain("Gonzalo", chrome);
        Assert.DoesNotContain("#", chrome);
    }
}
