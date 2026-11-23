using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;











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



            cut.Find("input[type='number']").Input("1,5");
            Submit(cut);

            _cashShift.Verify(s => s.StartShiftAsync(It.IsAny<StartShiftRequest>(), It.IsAny<CancellationToken>()), Times.Never);

            var input = cut.Find("input[type='number']");
            Assert.Equal("true", input.GetAttribute("aria-invalid"));
            Assert.Contains("monto válido", cut.Find("[data-testid='open-shift-amount-error']").TextContent);


            var error = cut.Find("[data-testid='open-shift-amount-error']");
            Assert.Equal("alert", error.GetAttribute("role"));
            Assert.Equal(input.GetAttribute("aria-describedby"), error.GetAttribute("id"));
        });
    }
}
