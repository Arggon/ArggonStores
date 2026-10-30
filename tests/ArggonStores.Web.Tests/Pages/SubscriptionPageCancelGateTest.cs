using ArggonStores.Shared.Billing;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// #745 A: baja/arrepentimiento UI + ConsumerRightsStrip hidden unless SelfServiceCancelEnabled.
/// Strip reappears automatically when the flag is on (Legal #1068 should).
/// </summary>
public class SubscriptionPageCancelGateTest : BunitContext
{
    private readonly Mock<ISubscriptionBillingClient> _billing = new();
    private readonly Mock<IStoreAccessState> _access = new();

    public SubscriptionPageCancelGateTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _access.SetupGet(a => a.Loaded).Returns(true);
        _access.SetupGet(a => a.SubscriptionsEnabled).Returns(true);
        _access.Setup(a => a.EnsureLoadedAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Services.AddSingleton(_billing.Object);
        Services.AddSingleton(_access.Object);
    }

    private void Setup(bool selfServiceCancelEnabled, StoreSubscriptionDto? sub = null)
    {
        _billing.Setup(b => b.GetPublishedCatalogAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicBillingCatalogDto
            {
                SubscriptionsEnabled = true,
                SelfServiceCancelEnabled = selfServiceCancelEnabled,
                Plans = Array.Empty<SubscriptionPlanDto>(),
            });
        _billing.Setup(b => b.GetStoreSubscriptionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);
    }

    private static StoreSubscriptionDto ActiveSub() => new()
    {
        StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"),
        Status = "Active",
        PlanCode = "B0",
        PlanDisplayName = "Emprendedor",
        PlanAmountArs = 19999m,
        TrialStartedAt = DateTime.UtcNow.AddDays(-100),
        TrialEndsAt = DateTime.UtcNow.AddDays(-10),
        HasPaymentMethod = true,
    };

    [Fact]
    public void Hides_RightsStrip_AndDeepLinkForms_WhenFlagOff()
    {
        Setup(selfServiceCancelEnabled: false, sub: ActiveSub());
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("/inventory/subscription?view=baja");
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Estado de la suscripción", cut.Markup));
        Assert.DoesNotContain("BOTÓN DE BAJA DE SERVICIO", cut.Markup);
        Assert.DoesNotContain("BOTÓN DE ARREPENTIMIENTO", cut.Markup);
        Assert.DoesNotContain("Confirmar baja", cut.Markup);
        Assert.DoesNotContain("Confirmar arrepentimiento", cut.Markup);
        Assert.DoesNotContain("Tus derechos", cut.Markup);
    }

    [Fact]
    public void Shows_RightsStrip_WhenFlagOn()
    {
        Setup(selfServiceCancelEnabled: true, sub: ActiveSub());
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("/inventory/subscription");
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Estado de la suscripción", cut.Markup));
        Assert.Contains("Tus derechos", cut.Markup);
    }

    [Fact]
    public void Shows_BajaForm_WhenFlagOn()
    {
        Setup(selfServiceCancelEnabled: true, sub: ActiveSub());
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("/inventory/subscription?view=baja");
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Confirmar baja", cut.Markup));
        Assert.Contains("BOTÓN DE BAJA DE SERVICIO", cut.Markup);
        Assert.Contains("Tus derechos", cut.Markup);
        Assert.Contains("Acceso directo. Sin registración ni pasos extras.", cut.Markup);
        Assert.DoesNotContain("Etiquetas exactas", cut.Markup);
        Assert.DoesNotContain("Disp. 954/2025", cut.Markup);
        Assert.DoesNotContain("Contacto", cut.Markup);
        Assert.DoesNotContain("24 h", cut.Markup);
    }

    [Fact]
    public void Shows_ArrepentimientoForm_WhenFlagOn()
    {
        Setup(selfServiceCancelEnabled: true, sub: ActiveSub());
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("/inventory/subscription?view=arrepentimiento");
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Confirmar arrepentimiento", cut.Markup));
        Assert.Contains("BOTÓN DE ARREPENTIMIENTO", cut.Markup);
        Assert.Contains("Tus derechos", cut.Markup);
        Assert.Contains("documento que anula o reduce esa Factura C", cut.Markup);
        Assert.DoesNotContain("Contacto", cut.Markup);
        Assert.DoesNotContain("24 h", cut.Markup);
    }
}
