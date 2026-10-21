using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Regression coverage for bug-decimal-culture-bind-trap-money-inputs on the open-shift modal:
/// the opening balance is an HTML number input whose DOM value is always canonical whatever
/// the browser locale. Committing "10.5" must open the shift with 10.5 (never 105), ambiguous
/// text must be rejected visibly, and the rendered attributes must be invariant.
/// </summary>
/// <remarks>
/// Mutates the process-global culture, so it joins the non-parallel
/// <see cref="CultureSensitiveCollection"/>.
/// </remarks>
[Collection(nameof(CultureSensitiveCollection))]
public class OpenShiftModalCultureTest : BunitContext
{
    private readonly Mock<ICashShiftService> _cashShift = new();
    private readonly Mock<IShiftActionService> _shiftActions = new();

    public OpenShiftModalCultureTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule("./js/modalDialog.js");
        Services.AddSingleton(_cashShift.Object);
        Services.AddSingleton(_shiftActions.Object);
    }

    private IRenderedComponent<OpenShiftModal> RenderAndShow()
    {
        var cut = Render<OpenShiftModal>();
        cut.InvokeAsync(() => cut.Instance.Show());
        return cut;
    }

    private void Submit(IRenderedComponent<OpenShiftModal> cut)
        => cut.FindAll("button").First(b => b.TextContent.Contains("Abrir turno")).Click();

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public void OpeningBalanceInput_UnderCommaDecimalCulture_RendersCanonicalAttributes(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            var cut = RenderAndShow();

            var input = cut.Find("input[type='number']");
            Assert.True(string.IsNullOrEmpty(input.GetAttribute("value")));
            Assert.Equal("Ej.: 20000", input.GetAttribute("placeholder"));
            Assert.Equal("0.01", input.GetAttribute("step"));
            Assert.Equal("0", input.GetAttribute("min"));
        });
    }

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public void OpeningBalance_DotDecimal_OpensShiftWithTypedValue(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            StartShiftRequest? captured = null;
            _cashShift
                .Setup(s => s.StartShiftAsync(It.IsAny<StartShiftRequest>(), It.IsAny<CancellationToken>()))
                .Callback<StartShiftRequest, CancellationToken>((request, _) => captured = request)
                .ReturnsAsync(new CashShiftResponse());

            var cut = RenderAndShow();
            cut.Find("input[type='number']").Input("10.5");
            Submit(cut);

            Assert.NotNull(captured);
            Assert.Equal(10.5m, captured!.OpeningBalance);
        });
    }

    [Fact]
    public void OpeningBalance_AmbiguousCommaDecimal_IsRejectedVisibly()
    {
        TestCultureScope.Run("es-AR", () =>
        {
            var cut = RenderAndShow();

            // "1,5" is not a canonical number-input value; an invariant parse with
            // NumberStyles.Number would open the shift with 15.
            cut.Find("input[type='number']").Input("1,5");
            Submit(cut);

            _cashShift.Verify(s => s.StartShiftAsync(It.IsAny<StartShiftRequest>(), It.IsAny<CancellationToken>()), Times.Never);

            var input = cut.Find("input[type='number']");
            Assert.Equal("true", input.GetAttribute("aria-invalid"));
            Assert.Contains("monto válido", cut.Find("[data-testid='open-shift-amount-error']").TextContent);
            // The rejection is announced (role="alert") and linked back to the
            // input (aria-describedby → error id) — spec invalid-input-feedback-144.
            var error = cut.Find("[data-testid='open-shift-amount-error']");
            Assert.Equal("alert", error.GetAttribute("role"));
            Assert.Equal(input.GetAttribute("aria-describedby"), error.GetAttribute("id"));
        });
    }
}
