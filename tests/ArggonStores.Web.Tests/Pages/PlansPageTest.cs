using ArggonStores.Shared.Billing;
using ArggonStores.Web.Pages.Marketplace;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class PlansPageTest : BunitContext
{
    public PlansPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var billing = new Mock<ISubscriptionBillingClient>();
        billing.Setup(b => b.GetPublishedPlansAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<SubscriptionPlanDto>
            {
                new() { Code = "B0", DisplayName = "Emprendedor", AmountArs = 19999m, VolumeMinArs = 0, VolumeMaxArs = 1500001, IsSelfServe = true },
                new() { Code = "B4", DisplayName = "Empresa+", AmountArs = 349999m, VolumeMinArs = 40000001, IsSelfServe = false },
            });
        Services.AddSingleton(billing.Object);
    }

    [Fact]
    public void Renders_FacturaC_And_Hablemos_For_B4()
    {
        var cut = Render<Plans>();
        cut.WaitForAssertion(() => Assert.Contains("PRECIO SIN IMPUESTOS NACIONALES", cut.Markup));
        Assert.Contains("Factura C", cut.Markup);
        Assert.Contains("Hablemos", cut.Markup);
        Assert.Contains("Empezar 3 meses gratis", cut.Markup);
        Assert.DoesNotContain("!", cut.Markup); // no exclamation marks in copy
        Assert.DoesNotContain("IVA incluido", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }
}
