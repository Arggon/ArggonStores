using ArggonStores.Shared.Billing;
using ArggonStores.Web.Pages.Marketplace;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

public class PlansPageTest : BunitContext
{
    private readonly Mock<ISubscriptionBillingClient> _billing = new();

    public PlansPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(_billing.Object);
    }

    private void SetupCatalog(bool subscriptionsEnabled, bool selfServiceCancelEnabled = false)
    {
        _billing.Setup(b => b.GetPublishedCatalogAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicBillingCatalogDto
            {
                SubscriptionsEnabled = subscriptionsEnabled,
                SelfServiceCancelEnabled = selfServiceCancelEnabled,
                Plans =
                [
                    new() { Code = "B0", DisplayName = "Emprendedor", AmountArs = 19999m, VolumeMinArs = 0, VolumeMaxArs = 1500001, IsSelfServe = true },
                    new() { Code = "B4", DisplayName = "Empresa+", AmountArs = 349999m, VolumeMinArs = 40000001, IsSelfServe = false },
                ],
            });
    }

    [Fact]
    public void Renders_FacturaC_Hablemos_TrialCta_WhenBillingOn()
    {
        SetupCatalog(subscriptionsEnabled: true);
        var cut = Render<Plans>();
        cut.WaitForAssertion(() => Assert.Contains("PRECIO SIN IMPUESTOS NACIONALES", cut.Markup));
        Assert.Contains("Factura C", cut.Markup);
        Assert.Contains("Hablemos", cut.Markup);
        Assert.Contains("Empezar 3 meses gratis", cut.Markup);
        Assert.DoesNotContain("BOTÓN DE BAJA DE SERVICIO", cut.Markup);
        Assert.DoesNotContain("BOTÓN DE ARREPENTIMIENTO", cut.Markup);
        Assert.Contains("próximamente", cut.Markup);
        Assert.Contains("conforme a los Términos §4.1.4", cut.Markup);
        Assert.DoesNotContain("#739", cut.Markup);
        Assert.DoesNotContain("!", cut.Markup);
        Assert.DoesNotContain("IVA incluido", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Shows_CancelButtons_OnlyWhenSelfServiceCancelEnabled()
    {
        SetupCatalog(subscriptionsEnabled: true, selfServiceCancelEnabled: true);
        var cut = Render<Plans>();
        cut.WaitForAssertion(() => Assert.Contains("BOTÓN DE BAJA DE SERVICIO", cut.Markup));
        Assert.Contains("BOTÓN DE ARREPENTIMIENTO", cut.Markup);
        Assert.Contains("Tus derechos", cut.Markup);
    }

    [Fact]
    public void Shows_FreeOpenSourceAndCommercialModel_WhenBillingOff()
    {
        SetupCatalog(subscriptionsEnabled: false);
        var cut = Render<Plans>();
        cut.WaitForAssertion(() => Assert.Contains("Crear tienda", cut.Markup));
        Assert.DoesNotContain("Empezar 3 meses gratis", cut.Markup);
        Assert.Contains("Nube oficial gratis", cut.Markup);
        Assert.Contains("Self-Hosting federado", cut.Markup);
        Assert.Contains("Licencia comercial y socios", cut.Markup);
        Assert.Contains("AGPL-3.0", cut.Markup);
        Assert.DoesNotContain("BOTÓN DE BAJA DE SERVICIO", cut.Markup);
        Assert.DoesNotContain("BOTÓN DE ARREPENTIMIENTO", cut.Markup);
    }
}
