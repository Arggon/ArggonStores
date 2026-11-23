using ArggonStores.Shared.Payment;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Web.Tests.Components;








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
    public void Shown_RendersNamedDialog_WithStepSpecificTitle()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m));

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Seleccionar método de pago", cut.Find($"#{labelledBy}").TextContent.Trim());


        cut.FindAll("button").First(b => b.TextContent.Contains("Efectivo")).Click();

        Assert.Equal("Pago en efectivo", cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public void Escape_ClosesDialog()
    {
        var cancelled = false;
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m)
            .Add(c => c.OnCancel, () => cancelled = true));

        cut.Find("[role='dialog']").KeyDown("Escape");

        Assert.True(cancelled);
    }

    [Fact]
    public void DisabledStore_OffersOnlyCash_AndDoesNotMountSdk()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m)
            .Add(c => c.CardPaymentEnabled, false));

        Assert.Contains("Efectivo", cut.Markup);
        Assert.DoesNotContain("Tarjeta (Mercado Pago)", cut.Markup);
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
        Assert.Contains("Tarjeta (Mercado Pago)", cut.Markup);
        Assert.DoesNotContain("pos-mercadopago-brick-container", cut.Markup);
    }

    [Fact]
    public async Task EnabledStore_SelectingCard_RaisesOnSelectCard()
    {
        var selected = false;
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m)
            .Add(c => c.CardPaymentEnabled, true)
            .Add(c => c.OnSelectCard, () => selected = true));

        cut.FindAll("button").First(b => b.TextContent.Contains("Tarjeta")).Click();

        Assert.True(selected);
    }




    [Fact]
    public void CashStep_SubmissionFailure_ShowsMessageInModal()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m));

        cut.FindAll("button").First(b => b.TextContent.Contains("Efectivo")).Click();

        cut.Render(p => p.Add(c => c.SubmissionFailure,
            new CheckoutPaymentModal.PaymentSubmissionFailure(
                "Error en venta: Insufficient stock for product Apple Juice 1L.")));

        Assert.Contains("Insufficient stock for product Apple Juice 1L.", cut.Markup);
    }



    [Fact]
    public void CashStep_RepeatedFailure_IsShownAgain()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m));

        cut.FindAll("button").First(b => b.TextContent.Contains("Efectivo")).Click();

        cut.Render(p => p.Add(c => c.SubmissionFailure,
            new CheckoutPaymentModal.PaymentSubmissionFailure("Error en venta: boom")));
        Assert.Contains("boom", cut.Markup);


        cut.Find("button[aria-label='Cerrar']").Click();
        cut.WaitForAssertion(
            () => Assert.DoesNotContain("boom", cut.Markup),
            TimeSpan.FromSeconds(5));

        cut.Render(p => p.Add(c => c.SubmissionFailure,
            new CheckoutPaymentModal.PaymentSubmissionFailure("Error en venta: boom")));
        Assert.Contains("boom", cut.Markup);
    }






    [Fact]
    public void AriaDisabled_RendersExplicitTrueFalse_Strings()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m));

        cut.FindAll("button").First(b => b.TextContent.Contains("Efectivo")).Click();



        var complete = cut.FindAll("button").First(b => b.TextContent.Contains("Completar venta"));
        Assert.Equal("true", complete.GetAttribute("aria-disabled"));

        cut.Find("[data-testid='checkout-cash-input']").Input("100,5");



        Assert.Equal("false", cut.FindAll("button")
            .First(b => b.TextContent.Contains("Completar venta"))
            .GetAttribute("aria-disabled"));
    }






    [Fact]
    public void CashStep_NonCanonicalText_IsRejectedVisibly_RawTextPreserved_CompletionBlocked()
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, 100m));

        cut.FindAll("button").First(b => b.TextContent.Contains("Efectivo")).Click();

        cut.Find("[data-testid='checkout-cash-input']").Input("1.234");

        var input = cut.Find("[data-testid='checkout-cash-input']");
        Assert.Equal("1.234", input.GetAttribute("value"));
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        var error = cut.Find("span[role='alert']");
        Assert.Contains("monto válido", error.TextContent);
        Assert.Equal(error.GetAttribute("id"), input.GetAttribute("aria-describedby"));
        Assert.Equal("true", cut.FindAll("button")
            .First(b => b.TextContent.Contains("Completar venta"))
            .GetAttribute("aria-disabled"));
    }



    [Fact]
    public void Dialog_TotalAndPadding_AreResponsive()
    {
        var cut = Render<CheckoutPaymentModal>(p => p.Add(c => c.Show, true).Add(c => c.Total, 834.90m));

        var dialogClass = cut.Find("[role='dialog']").GetAttribute("class");
        Assert.Contains("min-w-0", dialogClass);
        Assert.Contains("sm:p-8", dialogClass);
        var total = cut.FindAll("p").First(p => p.GetAttribute("class")!.Contains("font-extrabold"));
        Assert.Contains("text-[length:min(2.25rem,11vw)]", total.GetAttribute("class"));
    }
}
