using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Regression coverage for bug-decimal-culture-bind-trap-money-inputs on the cash-movement
/// modal: the pay-in/pay-out amount is an HTML number input whose DOM value is always
/// canonical whatever the browser locale. Committing "10.5" must record 10.5 (never 105),
/// ambiguous text must be rejected visibly, and the rendered attributes must be invariant.
/// </summary>
/// <remarks>
/// Mutates the process-global culture, so it joins the non-parallel
/// <see cref="CultureSensitiveCollection"/>.
/// </remarks>
[Collection(nameof(CultureSensitiveCollection))]
public class CashMovementModalCultureTest : BunitContext
{
    private readonly Mock<ICashShiftService> _cashShift = new();
    private readonly Mock<IShiftActionService> _shiftActions = new();

    public CashMovementModalCultureTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule("./js/modalDialog.js");
        Services.AddSingleton(_cashShift.Object);
        Services.AddSingleton(_shiftActions.Object);
    }

    private IRenderedComponent<CashMovementModal> RenderAndShow(string mode)
    {
        var cut = Render<CashMovementModal>();
        cut.InvokeAsync(() =>
        {
            if (mode == "payin")
            {
                cut.Instance.ShowPayIn();
            }
            else
            {
                cut.Instance.ShowPayOut();
            }
        });
        return cut;
    }

    private static void Submit(IRenderedComponent<CashMovementModal> cut, string mode)
        => cut.FindAll("button").First(b => b.TextContent.Contains(mode == "payin" ? "Ingresar" : "Retirar")).Click();

    [Theory]
    [InlineData("es-AR", "payin")]
    [InlineData("es-MX", "payout")]
    public void AmountInput_UnderCommaDecimalCulture_RendersCanonicalAttributes(string cultureName, string mode)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            var cut = RenderAndShow(mode);

            var input = cut.Find("input[type='number']");
            Assert.Equal("0", input.GetAttribute("value"));
            Assert.Equal("0.01", input.GetAttribute("step"));
            Assert.Equal("0.01", input.GetAttribute("min"));
        });
    }

    [Theory]
    [InlineData("es-AR", "payin")]
    [InlineData("es-MX", "payout")]
    public void Amount_DotDecimal_RecordsTypedValue(string cultureName, string mode)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            PayInRequest? payIn = null;
            PayOutRequest? payOut = null;
            _cashShift
                .Setup(s => s.PayInAsync(It.IsAny<PayInRequest>(), It.IsAny<CancellationToken>()))
                .Callback<PayInRequest, CancellationToken>((request, _) => payIn = request)
                .ReturnsAsync(new CashTransactionResponse());
            _cashShift
                .Setup(s => s.PayOutAsync(It.IsAny<PayOutRequest>(), It.IsAny<CancellationToken>()))
                .Callback<PayOutRequest, CancellationToken>((request, _) => payOut = request)
                .ReturnsAsync(new CashTransactionResponse());

            var cut = RenderAndShow(mode);
            cut.Find("input[type='number']").Input("10.5");
            Submit(cut, mode);

            if (mode == "payin")
            {
                Assert.NotNull(payIn);
                Assert.Equal(10.5m, payIn!.Amount);
            }
            else
            {
                Assert.NotNull(payOut);
                Assert.Equal(10.5m, payOut!.Amount);
            }
        });
    }

    [Fact]
    public void Amount_AmbiguousCommaDecimal_IsRejectedVisibly()
    {
        TestCultureScope.Run("es-AR", () =>
        {
            var cut = RenderAndShow("payin");

            // "1,5" is not a canonical number-input value; an invariant parse with
            // NumberStyles.Number would record a 15 movement.
            cut.Find("input[type='number']").Input("1,5");
            Submit(cut, "payin");

            _cashShift.Verify(s => s.PayInAsync(It.IsAny<PayInRequest>(), It.IsAny<CancellationToken>()), Times.Never);
            _cashShift.Verify(s => s.PayOutAsync(It.IsAny<PayOutRequest>(), It.IsAny<CancellationToken>()), Times.Never);

            var input = cut.Find("input[type='number']");
            Assert.Equal("true", input.GetAttribute("aria-invalid"));
            Assert.Contains("monto válido", cut.Find("[data-testid='cash-movement-amount-error']").TextContent);
            // The rejection is announced (role="alert") and linked back to the
            // input (aria-describedby → error id) — spec invalid-input-feedback-144.
            var error = cut.Find("[data-testid='cash-movement-amount-error']");
            Assert.Equal("alert", error.GetAttribute("role"));
            Assert.Equal(input.GetAttribute("aria-describedby"), error.GetAttribute("id"));
        });
    }
}
