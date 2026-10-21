using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Regression coverage for bug-decimal-culture-bind-trap-money-inputs on the adjust-shift
/// modal: the new closing balance is an HTML number input whose DOM value is always canonical
/// whatever the browser locale. Committing "10.5" must adjust with 10.5 (never 105),
/// ambiguous text must be rejected visibly, and the rendered attributes must be invariant.
/// </summary>
/// <remarks>
/// Mutates the process-global culture, so it joins the non-parallel
/// <see cref="CultureSensitiveCollection"/>.
/// </remarks>
[Collection(nameof(CultureSensitiveCollection))]
public class AdjustShiftModalCultureTest : BunitContext
{
    private readonly Mock<ICashShiftService> _cashShift = new();
    private readonly Mock<IShiftActionService> _shiftActions = new();

    public AdjustShiftModalCultureTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule("./js/modalDialog.js");
        Services.AddSingleton(_cashShift.Object);
        Services.AddSingleton(_shiftActions.Object);
    }

    private IRenderedComponent<AdjustShiftModal> RenderShift(decimal closingBalance = 90m)
        => Render<AdjustShiftModal>(p => p.Add(x => x.Shift, new CashShiftSummary
        {
            CashierName = "cajero",
            ExpectedBalance = 100m,
            ClosingBalance = closingBalance,
            Difference = closingBalance - 100m,
        }));

    private static void Submit(IRenderedComponent<AdjustShiftModal> cut)
        => cut.FindAll("button").First(b => b.TextContent.Contains("Ajustar cierre")).Click();

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public void NewClosingBalanceInput_UnderCommaDecimalCulture_RendersCanonicalValueAndAttributes(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            var cut = RenderShift(closingBalance: 10.5m);

            var input = cut.Find("input[type='number']");
            Assert.Equal("10.5", input.GetAttribute("value"));
            Assert.Equal("0.01", input.GetAttribute("step"));
            Assert.Equal("0", input.GetAttribute("min"));
        });
    }

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public void NewClosingBalance_DotDecimal_AdjustsWithTypedValue(string cultureName)
    {
        TestCultureScope.Run(cultureName, () =>
        {
            AdjustShiftRequest? captured = null;
            _cashShift
                .Setup(s => s.AdjustAsync(It.IsAny<Guid>(), It.IsAny<AdjustShiftRequest>(), It.IsAny<CancellationToken>()))
                .Callback<Guid, AdjustShiftRequest, CancellationToken>((_, request, _) => captured = request)
                .ReturnsAsync(new CashShiftResponse());

            var cut = RenderShift(closingBalance: 90m);
            cut.Find("input[type='number']").Input("10.5");
            Submit(cut);

            Assert.NotNull(captured);
            Assert.Equal(10.5m, captured!.NewClosingBalance);
        });
    }

    [Fact]
    public void NewClosingBalance_AmbiguousCommaDecimal_IsRejectedVisibly()
    {
        TestCultureScope.Run("es-AR", () =>
        {
            var cut = RenderShift(closingBalance: 90m);

            // "1,5" is not a canonical number-input value; an invariant parse with
            // NumberStyles.Number would adjust the shift to 15.
            cut.Find("input[type='number']").Input("1,5");
            Submit(cut);

            _cashShift.Verify(
                s => s.AdjustAsync(It.IsAny<Guid>(), It.IsAny<AdjustShiftRequest>(), It.IsAny<CancellationToken>()),
                Times.Never);

            var input = cut.Find("input[type='number']");
            Assert.Equal("true", input.GetAttribute("aria-invalid"));
            Assert.Contains("saldo debe ser", cut.Markup);
            // The rejection is announced (role="alert") and linked back to the
            // input (aria-describedby → error id) — spec invalid-input-feedback-144.
            var error = cut.Find("[data-testid='adjust-shift-balance-error']");
            Assert.Equal("alert", error.GetAttribute("role"));
            Assert.Equal(input.GetAttribute("aria-describedby"), error.GetAttribute("id"));
        });
    }
}
