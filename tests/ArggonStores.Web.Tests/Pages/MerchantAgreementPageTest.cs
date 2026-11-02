using ArggonStores.Shared.Store;
using ArggonStores.Web.Helpers;
using ArggonStores.Web.Pages.Public;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// /acuerdo chrome: draft banner + user-facing date from agreement-versions;
/// chrome never shows the raw version id (agreement body may still contain it).
/// Draft pages emit robots noindex (QA #1120).
/// </summary>
public class MerchantAgreementPageTest : BunitContext
{
    private readonly Mock<IStoreCrudService> _stores = new();

    public MerchantAgreementPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(_stores.Object);
        Services.AddSingleton(Mock.Of<ILogger<MerchantAgreement>>());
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

    private static string InfoChrome(IRenderedComponent<MerchantAgreement> page) =>
        page.Find("section.max-w-4xl > div.rounded-3xl").TextContent;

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
        Assert.Contains(">Anexo A (DPA)<", cut.Markup);
        Assert.DoesNotContain(">/dpa<", cut.Markup);
        Assert.DoesNotContain("min-h-11", cut.Markup);
        Assert.True(cut.Instance.ShouldNoIndex);
        Assert.Equal("noindex, nofollow", cut.Instance.RobotsMetaContent);
    }

    [Fact]
    public void Final_HidesDraftBanner_ShowsVigenteDesde_HidesRawIdInChrome_AndAllowsIndex()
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
        Assert.False(cut.Instance.ShouldNoIndex);
        Assert.Null(cut.Instance.RobotsMetaContent);
    }

    [Fact]
    public void VersionsLoadFailure_FailClosedNoIndex_AndLogs()
    {
        var logger = new Mock<ILogger<MerchantAgreement>>();
        Services.AddSingleton(logger.Object);
        _stores.Setup(s => s.GetAgreementVersionsAsync("es-AR", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var cut = Render<MerchantAgreement>();
        cut.WaitForAssertion(() => Assert.Contains("No pudimos cargar la versión del acuerdo.", InfoChrome(cut)));

        Assert.True(cut.Instance.ShouldNoIndex);
        Assert.Equal("noindex, nofollow", cut.Instance.RobotsMetaContent);
        logger.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((_, _) => true),
                It.IsAny<InvalidOperationException>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public void OperationCanceled_DoesNotLogOrMarkFailed()
    {
        var logger = new Mock<ILogger<MerchantAgreement>>();
        Services.AddSingleton(logger.Object);
        _stores.Setup(s => s.GetAgreementVersionsAsync("es-AR", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException());

        // Production Blazor aborts the lifecycle; bunit may or may not surface the exception.
        // The contract under test: cancellation is not treated as a versions-load failure.
        var ex = Record.Exception(() => Render<MerchantAgreement>());
        if (ex is not null)
        {
            Assert.True(
                ex is OperationCanceledException
                || ex.GetBaseException() is OperationCanceledException,
                $"Unexpected exception type: {ex}");
        }

        logger.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Never);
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
