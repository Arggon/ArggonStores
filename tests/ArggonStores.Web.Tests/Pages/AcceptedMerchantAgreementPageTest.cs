using ArggonStores.Shared.Store;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using ArggonStores.Web.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>#1064b Manager durable-medium page: label not raw id; body is accepted text.</summary>
public class AcceptedMerchantAgreementPageTest : BunitContext
{
    private static readonly Guid StoreId = Guid.Parse("AAAA1064-0000-4000-8000-000000000001");

    public AcceptedMerchantAgreementPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void RendersAcceptedLabel_AndBody_HidesRawVersionId()
    {
        var stores = new Mock<IStoreCrudService>();
        stores.Setup(s => s.GetAcceptedTermsDocumentAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MerchantAgreementAcceptedDocumentDto
            {
                Version = "2026-11-02-draft-3",
                Locale = "es-AR",
                Sha256 = new string('a', 64),
                AcceptedAtUtc = DateTimeOffset.Parse("2026-11-01T15:00:00Z"),
                BodyText = "Texto del acuerdo aceptado.\n<script>alert(1)</script>\nSin marcadores de tarea.",
            });

        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.StoreId).Returns(StoreId.ToString());

        var zones = new Mock<IDateTimeZoneService>();
        zones.Setup(z => z.GetTargetZoneAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(TimeZoneInfo.Utc);
        zones.Setup(z => z.Format(It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<TimeZoneInfo?>()))
            .Returns("01/11/2026");

        Services.AddSingleton(stores.Object);
        Services.AddSingleton(auth.Object);
        Services.AddSingleton(zones.Object);
        Services.AddSingleton(Mock.Of<ILogger<AcceptedMerchantAgreement>>());

        var cut = Render<AcceptedMerchantAgreement>();

        cut.WaitForAssertion(() => Assert.Contains("Versión del 02/11/2026 (borrador)", cut.Markup));
        Assert.Contains("Texto del acuerdo aceptado.", cut.Markup);
        Assert.DoesNotContain("2026-11-02-draft-3", cut.Find("[data-testid=accepted-agreement-version-label]").TextContent);
        Assert.DoesNotContain("TODO", cut.Markup, StringComparison.OrdinalIgnoreCase);
        // Blazor text binding must HTML-escape the body (no MarkupString).
        Assert.DoesNotContain("<script>alert(1)</script>", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("#1064", cut.Find("[data-testid=accepted-agreement-chrome]").TextContent);
        Assert.Contains("01/11/2026", cut.Markup);
    }
}
