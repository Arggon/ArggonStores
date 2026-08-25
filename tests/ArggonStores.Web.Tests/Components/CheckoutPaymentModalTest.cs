using ArggonStores.Shared.Payment;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// bUnit tests for the POS checkout card gating (spec
/// pos-mercadopago-availability — "POS UI hides card payment when the store is
/// disabled"). When the store is disabled the modal offers only Efectivo, never renders
/// the "Tarjeta (MercadoPago)" option, and therefore never mounts the MercadoPago SDK
/// brick. When enabled the option is offered and selecting it mounts the brick.
/// </summary>
public class CheckoutPaymentModalTest : BunitContext
{
    private readonly Mock<IKeyboardShortcutService> _shortcuts = new();

    public CheckoutPaymentModalTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        _shortcuts
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        Services.AddSingleton(_shortcuts.Object);
    }

    [Fact]
    public void DisabledStore_OffersOnlyCash_AndDoesNotMountSdk()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m)
            .Add(c => c.CardPaymentEnabled, false));

        Assert.Contains("Efectivo", cut.Markup);
        Assert.DoesNotContain("Tarjeta (MercadoPago)", cut.Markup);
        Assert.DoesNotContain("pos-mercadopago-brick-container", cut.Markup);
    }

    [Fact]
    public void EnabledStore_OffersCardOption()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m)
            .Add(c => c.CardPaymentEnabled, true));

        Assert.Contains("Efectivo", cut.Markup);
        Assert.Contains("Tarjeta (MercadoPago)", cut.Markup);
        Assert.DoesNotContain("pos-mercadopago-brick-container", cut.Markup);
    }

    [Fact]
    public void EnabledStore_SelectingCard_MountsSdkBrick()
    {
        var paymentPreferenceService = new Mock<IPaymentPreferenceService>();
        paymentPreferenceService
            .Setup(s => s.GetMercadoPagoConfigAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MercadoPagoConfig { Enabled = true, PublicKey = "APP_USR-PUBLIC_KEY_A" });
        Services.AddSingleton(paymentPreferenceService.Object);

        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m)
            .Add(c => c.CardPaymentEnabled, true));

        cut.FindAll("button").First(b => b.TextContent.Contains("Tarjeta")).Click();

        cut.WaitForAssertion(() => Assert.Contains("Pago con Tarjeta", cut.Markup));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("#pos-mercadopago-brick-container")));
    }
}
