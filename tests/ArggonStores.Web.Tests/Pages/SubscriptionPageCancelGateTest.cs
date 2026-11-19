using ArggonStores.Web.Tests.Common;
using ArggonStores.Shared.Billing;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// #745 A + Legal: baja/arrepentimiento UI hidden unless SelfServiceCancelEnabled;
/// empty optional note submits; response mappings; idempotent success shows trámite.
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
        Services.AddReceptorBillingFakes();
    }

    private void Setup(bool selfServiceCancelEnabled, StoreSubscriptionDto? sub = null, bool constanciaViewEnabled = false)
    {
        _billing.Setup(b => b.GetPublishedCatalogAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicBillingCatalogDto
            {
                SubscriptionsEnabled = true,
                SelfServiceCancelEnabled = selfServiceCancelEnabled,
                ConstanciaViewEnabled = constanciaViewEnabled,
                Plans = Array.Empty<SubscriptionPlanDto>(),
            });
        _billing.Setup(b => b.GetStoreSubscriptionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);
        _billing.Setup(b => b.ListConstanciasAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SubscriptionConstanciaSummaryDto>());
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
        Assert.Contains("Nota opcional", cut.Markup);
        Assert.Contains($"maxlength=\"{SubscriptionBillingClient.NoteMaxLength}\"", cut.Markup);
        Assert.DoesNotContain("Etiquetas exactas", cut.Markup);
        Assert.DoesNotContain("Disp. 954/2025", cut.Markup);
        Assert.DoesNotContain("Contacto", cut.Markup);
        Assert.DoesNotContain("24 h", cut.Markup);
        Assert.DoesNotContain("minlength", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("contanos por qué", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("!", cut.Markup);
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

    [Fact]
    public void Baja_EmptyNote_SubmitsSuccessfully_AndShowsTramiteId()
    {
        // Legal N2: Confirmar baja works with Nota opcional empty (no minlength / nudge).
        Setup(selfServiceCancelEnabled: true, sub: ActiveSub());
        SubscriptionCancelRequest? captured = null;
        _billing.Setup(b => b.RequestBajaAsync(It.IsAny<SubscriptionCancelRequest>(), It.IsAny<CancellationToken>()))
            .Callback<SubscriptionCancelRequest, CancellationToken>((req, _) => captured = req)
            .ReturnsAsync(new SubscriptionActionResultDto
            {
                Ok = true,
                Message = "ok",
                TramiteId = "TR-EMPTY-001",
            });

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("/inventory/subscription?view=baja");
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Confirmar baja", cut.Markup));

        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.Contains("Baja registrada", cut.Markup));
        Assert.Contains("Tu trámite quedó iniciado. Código:", cut.Markup);
        Assert.Contains("TR-EMPTY-001", cut.Markup);
        Assert.NotNull(captured);
        Assert.True(string.IsNullOrEmpty(captured!.Note));
        Assert.DoesNotContain("Contacto", cut.Markup);
        Assert.DoesNotContain("constancia-available-hint", cut.Markup);
    }

    [Fact]
    public void Baja_Success_ShowsConstanciaAvailableHint_WhenViewFlagOn()
    {
        Setup(selfServiceCancelEnabled: true, sub: ActiveSub(), constanciaViewEnabled: true);
        _billing.Setup(b => b.RequestBajaAsync(It.IsAny<SubscriptionCancelRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubscriptionActionResultDto
            {
                Ok = true,
                Message = "ok",
                TramiteId = "TR-VIEW-001",
            });

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("/inventory/subscription?view=baja");
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Confirmar baja", cut.Markup));
        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.Contains("constancia-available-hint", cut.Markup));
        Assert.Contains("Tu constancia queda disponible en Mi suscripción", cut.Markup);
        Assert.Contains("Tus constancias", cut.Markup);
        Assert.Contains("TR-VIEW-001", cut.Markup);
    }

    [Fact]
    public void Baja_Idempotent200_ShowsSameTramiteId()
    {
        Setup(selfServiceCancelEnabled: true, sub: ActiveSub());
        _billing.Setup(b => b.RequestBajaAsync(It.IsAny<SubscriptionCancelRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubscriptionActionResultDto
            {
                Ok = true,
                Message = "Baja ya registrada.",
                TramiteId = "TR-IDEMP-9",
            });

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("/inventory/subscription?view=baja");
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Confirmar baja", cut.Markup));
        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.Contains("TR-IDEMP-9", cut.Markup));
        Assert.Contains("Baja registrada", cut.Markup);
        Assert.Contains("Tu trámite quedó iniciado. Código:", cut.Markup);
    }

    [Fact]
    public void Baja_NotEligible_ShowsAlert_StaysOnConfirm()
    {
        Setup(selfServiceCancelEnabled: true, sub: ActiveSub());
        _billing.Setup(b => b.RequestBajaAsync(It.IsAny<SubscriptionCancelRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubscriptionActionResultDto
            {
                Ok = false,
                Code = SelfServiceCancelErrorCodes.NotEligible,
                Message = "No podés darte de baja en este estado.",
            });

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("/inventory/subscription?view=baja");
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Confirmar baja", cut.Markup));
        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.Contains("No podés darte de baja en este estado.", cut.Markup));
        Assert.Contains("role=\"alert\"", cut.Markup);
        Assert.Contains("Confirmar baja", cut.Markup);
        Assert.DoesNotContain("Baja registrada", cut.Markup);
    }

    [Fact]
    public void Arrepentimiento_WindowClosed_ShowsClosedState()
    {
        Setup(selfServiceCancelEnabled: true, sub: ActiveSub());
        _billing.Setup(b => b.RequestArrepentimientoAsync(It.IsAny<SubscriptionCancelRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubscriptionActionResultDto
            {
                Ok = false,
                Code = SelfServiceCancelErrorCodes.WindowClosed,
                Message = "Pasaron los 10 días corridos.",
            });

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("/inventory/subscription?view=arrepentimiento");
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Confirmar arrepentimiento", cut.Markup));
        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.Contains("Pasaron los 10 días corridos.", cut.Markup));
        Assert.Contains("data-testid=\"arrep-closed\"", cut.Markup);
        Assert.DoesNotContain("Arrepentimiento registrado", cut.Markup);
        Assert.DoesNotContain("Contacto", cut.Markup);
    }

    [Fact]
    public void Baja_OkWithoutTramiteId_DoesNotShowSuccess()
    {
        Setup(selfServiceCancelEnabled: true, sub: ActiveSub());
        _billing.Setup(b => b.RequestBajaAsync(It.IsAny<SubscriptionCancelRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubscriptionActionResultDto { Ok = true, Message = "", TramiteId = null });

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("/inventory/subscription?view=baja");
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Confirmar baja", cut.Markup));
        cut.Find("button").Click();

        cut.WaitForAssertion(() =>
            Assert.Contains(SubscriptionBillingClient.MissingCodigoBajaMessage, cut.Markup));
        Assert.DoesNotContain("Baja registrada", cut.Markup);
        Assert.DoesNotContain("El servidor aceptó el pedido", cut.Markup);
    }

    [Fact]
    public void Arrepentimiento_OkWithoutTramiteId_DoesNotShowSuccess()
    {
        Setup(selfServiceCancelEnabled: true, sub: ActiveSub());
        _billing.Setup(b => b.RequestArrepentimientoAsync(It.IsAny<SubscriptionCancelRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubscriptionActionResultDto { Ok = true, Message = "", TramiteId = null });

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("/inventory/subscription?view=arrepentimiento");
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Confirmar arrepentimiento", cut.Markup));
        cut.Find("button").Click();

        cut.WaitForAssertion(() =>
            Assert.Contains(SubscriptionBillingClient.MissingCodigoArrepentimientoMessage, cut.Markup));
        Assert.DoesNotContain("Arrepentimiento registrado", cut.Markup);
        Assert.DoesNotContain("No des por hecha la baja", cut.Markup);
        Assert.DoesNotContain("El servidor aceptó el pedido", cut.Markup);
    }

    [Fact]
    public void Baja_NoteCounter_AndMaxLength_Present()
    {
        Setup(selfServiceCancelEnabled: true, sub: ActiveSub());
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("/inventory/subscription?view=baja");
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Confirmar baja", cut.Markup));

        var textarea = cut.Find("#baja-note");
        Assert.Equal(SubscriptionBillingClient.NoteMaxLength.ToString(), textarea.GetAttribute("maxlength"));
        Assert.Contains($"0 / {SubscriptionBillingClient.NoteMaxLength}", cut.Markup);
    }
}
