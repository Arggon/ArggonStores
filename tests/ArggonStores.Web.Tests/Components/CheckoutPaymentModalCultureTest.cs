using AngleSharp.Dom;

using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Regression coverage for bug-checkout-payment-text-money-culture: the checkout payment modal's
/// cash amount is a text input, so the POS owns its grammar instead of parsing with the current
/// culture. Typing "10.5" or "10,5" must reach the sale as 10.5 under both comma- and dot-decimal
/// locales, and text outside the grammar must be rejected visibly without ever reaching the sale.
/// </summary>
/// <remarks>
/// Mutates the process-global culture, so it joins the non-parallel
/// <see cref="CultureSensitiveCollection"/>.
/// </remarks>
[Collection(nameof(CultureSensitiveCollection))]
public class CheckoutPaymentModalCultureTest : BunitContext
{
    private readonly List<(decimal CashTendered, string PaymentMethod)> _completed = [];

    public CheckoutPaymentModalCultureTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        var shortcuts = new Mock<IKeyboardShortcutService>();
        shortcuts
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        Services.AddSingleton(shortcuts.Object);
    }

    private IRenderedComponent<CheckoutPaymentModal> RenderCashStep(decimal total)
    {
        var cut = Render<CheckoutPaymentModal>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Total, total)
            .Add(c => c.OnComplete, EventCallback.Factory.Create<(decimal CashTendered, string PaymentMethod)>(
                this, _completed.Add)));

        cut.FindAll("button").First(b => b.TextContent.Contains("Efectivo")).Click();
        return cut;
    }

    // Re-found after every interaction: the element wrapper is not stable across re-renders.
    private static IElement CashInput(IRenderedComponent<CheckoutPaymentModal> cut)
        => cut.Find("[data-testid='checkout-cash-input']");

    private static IElement CompleteButton(IRenderedComponent<CheckoutPaymentModal> cut)
        => cut.FindAll("button").First(b => b.TextContent.Contains("Completar venta"));

    [Theory]
    [InlineData("10.5")]
    [InlineData("10,5")]
    public void CashInput_DotOrCommaDecimal_UnderCommaDecimalCulture_ReachesTheSaleAsTenPointFive(string typed)
    {
        TestCultureScope.Run("es-AR", () =>
        {
            var cut = RenderCashStep(8m);

            CashInput(cut).Input(typed);

            // 10.5 received against an 8.00 total: 2.50 change and confirm enabled — never 105.
            Assert.Contains("$2,50", cut.Markup);
            Assert.False(CompleteButton(cut).HasAttribute("disabled"));
            Assert.Null(CashInput(cut).GetAttribute("aria-invalid"));
            Assert.Equal(typed, CashInput(cut).GetAttribute("value"));

            CompleteButton(cut).Click();

            var completed = Assert.Single(_completed);
            Assert.Equal(10.5m, completed.CashTendered);
            Assert.Equal("Cash", completed.PaymentMethod);
        });
    }

    [Theory]
    [InlineData("es-MX")]
    [InlineData("en-US")]
    public void CashInput_CommaDecimal_UnderDotDecimalCulture_StillMeansTenPointFive(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            var cut = RenderCashStep(8m);

            CashInput(cut).Input("10,5");

            Assert.Contains("$2,50", cut.Markup);
            Assert.Null(CashInput(cut).GetAttribute("aria-invalid"));
        });
    }

    // The Enter shortcut is the cashier's main confirmation path, so it must keep working with
    // the locale-neutral grammar (spec pos-checkout-payment-073 "Enter confirms cash payment").
    [Fact]
    public void Enter_WithCommaDecimalUnderDotDecimalCulture_ConfirmsTheCashSale()
    {
        TestCultureScope.Run("es-MX", () =>
        {
            var cut = RenderCashStep(8m);

            CashInput(cut).Input("10,5");
            CashInput(cut).KeyDown("Enter");

            cut.WaitForAssertion(() =>
            {
                var completed = Assert.Single(_completed);
                Assert.Equal(10.5m, completed.CashTendered);
                Assert.Equal("Cash", completed.PaymentMethod);
            });
        });
    }

    [Fact]
    public void CashInput_ChangeRecalculatesLive_WhenTheAmountDropsBelowTheTotal()
    {
        TestCultureScope.Run("es-AR", () =>
        {
            var cut = RenderCashStep(8m);

            CashInput(cut).Input("10,5");
            Assert.Contains("$2,50", cut.Markup);
            Assert.False(CompleteButton(cut).HasAttribute("disabled"));

            CashInput(cut).Input("5");
            Assert.Contains("Insuficiente", cut.Markup);
            Assert.True(CompleteButton(cut).HasAttribute("disabled"));
        });
    }

    [Theory]
    [InlineData("1.234,56")]   // grouped text is not a number under any culture
    [InlineData("1,200.50")]
    [InlineData("1,500")]      // three-digit tail: 1.5 or 1500? Refused, never guessed
    [InlineData("1.500")]
    [InlineData("1.2.3")]
    [InlineData("10a")]
    [InlineData("-5")]
    public void CashInput_AmbiguousOrMalformedText_IsRejectedVisibly_AndNeverReachesTheSale(string typed)
    {
        TestCultureScope.Run("es-AR", () =>
        {
            var cut = RenderCashStep(8m);

            CashInput(cut).Input(typed);

            Assert.Equal("true", CashInput(cut).GetAttribute("aria-invalid"));
            Assert.Contains("monto válido", cut.Find("[role='alert']").TextContent);
            Assert.Contains("Insuficiente", cut.Markup);
            Assert.True(CompleteButton(cut).HasAttribute("disabled"));

            // Neither the (disabled) button nor Enter may submit the rejected amount.
            CompleteButton(cut).Click();
            CashInput(cut).KeyDown("Enter");
            Assert.Empty(_completed);

            // Correcting the text clears the rejection and re-enables the confirmation.
            CashInput(cut).Input("10,5");
            Assert.Null(CashInput(cut).GetAttribute("aria-invalid"));
            Assert.Empty(cut.FindAll("[role='alert']"));
            Assert.False(CompleteButton(cut).HasAttribute("disabled"));
        });
    }

    [Fact]
    public void CashInput_EmptyText_ShowsNoError_AndKeepsConfirmDisabled()
    {
        TestCultureScope.Run("es-AR", () =>
        {
            var cut = RenderCashStep(8m);

            Assert.Null(CashInput(cut).GetAttribute("aria-invalid"));
            Assert.Contains("Insuficiente", cut.Markup);
            Assert.True(CompleteButton(cut).HasAttribute("disabled"));

            // Deleting the amount returns to the neutral empty state, not to an error.
            CashInput(cut).Input("10,5");
            CashInput(cut).Input("");

            Assert.Null(CashInput(cut).GetAttribute("aria-invalid"));
            Assert.Contains("Insuficiente", cut.Markup);
        });
    }

    [Fact]
    public void CashInput_TrailingSeparator_IsATransientWholeNumber_NotAnError()
    {
        TestCultureScope.Run("es-AR", () =>
        {
            var cut = RenderCashStep(8m);

            CashInput(cut).Input("10,");

            Assert.Null(CashInput(cut).GetAttribute("aria-invalid"));
            Assert.Contains("$2,00", cut.Markup);   // 10 - 8, recomputed live
        });
    }

    // The locale-neutral grammar is why the field must stay a text input: a number input drops
    // the comma in Chromium ("10,5" becomes the DOM value "105"), the very 10x over-tender this
    // fix prevents.
    [Fact]
    public void CashInput_StaysATextInput_WithThePrefixAndDecimalKeyboard()
    {
        var cut = RenderCashStep(8m);

        var input = CashInput(cut);
        Assert.Equal("text", input.GetAttribute("type"));
        Assert.Equal("decimal", input.GetAttribute("inputmode"));
        Assert.Contains(cut.FindAll("span"), s => s.TextContent == "$");
    }
}
