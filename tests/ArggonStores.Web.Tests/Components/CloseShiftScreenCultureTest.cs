using ArggonStores.Web.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Regression coverage for bug-decimal-culture-bind-trap-money-inputs on the close-shift
/// screen: the declared balance is an HTML number input whose DOM value is always canonical
/// whatever the browser locale. Committing "10.5" must close the shift with 10.5 (never 105),
/// ambiguous text must be rejected visibly, and the rendered attributes must be invariant.
/// </summary>
/// <remarks>
/// Mutates the process-global culture, so it joins the non-parallel
/// <see cref="CultureSensitiveCollection"/>.
/// </remarks>
[Collection(nameof(CultureSensitiveCollection))]
public class CloseShiftScreenCultureTest : BunitContext
{
    private readonly Mock<ICashShiftService> _cashShift = new();
    private readonly Mock<IShiftActionService> _shiftActions = new();
    private readonly Mock<IDateTimeZoneService> _dateTimeZone = new();
    private readonly Mock<IKeyboardShortcutService> _shortcuts = new();

    public CloseShiftScreenCultureTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.StoreId).Returns(Guid.NewGuid().ToString());
        Services.AddSingleton(authState.Object);

        _cashShift
            .Setup(s => s.GetCurrentShiftAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CashShiftResponse>(
                new CashShiftResponse
                {
                    CashierName = "cajero",
                    Status = "Open",
                    OpenedAt = new DateTime(2026, 8, 1, 3, 0, 0, 0, DateTimeKind.Utc),
                    ExpectedBalance = 100m,
                },
                false, false, null, false));
        _shortcuts
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>?>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());

        Services.AddSingleton(_cashShift.Object);
        Services.AddSingleton(_shiftActions.Object);
        Services.AddSingleton(_dateTimeZone.Object);
        Services.AddSingleton(_shortcuts.Object);
    }

    private async Task<IRenderedComponent<CloseShiftScreen>> RenderAndShowAsync()
    {
        var cut = Render<CloseShiftScreen>();
        await cut.InvokeAsync(() => cut.Instance.Show());
        return cut;
    }

    private static void Submit(IRenderedComponent<CloseShiftScreen> cut)
        => cut.FindAll("button").First(b => b.TextContent.Contains("Confirmar Cierre")).Click();

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public async Task DeclaredBalanceInput_UnderCommaDecimalCulture_RendersCanonicalAttributes(string cultureName)
    {
        await TestCultureScope.RunAsync(cultureName, async () =>
        {
            var cut = await RenderAndShowAsync();

            var input = cut.Find("input[type='number']");
            Assert.Equal("0", input.GetAttribute("value"));
            Assert.Equal("0.01", input.GetAttribute("step"));
            Assert.Equal("0", input.GetAttribute("min"));
        });
    }

    [Theory]
    [InlineData("es-AR")]
    [InlineData("es-MX")]
    public async Task DeclaredBalance_DotDecimal_ClosesShiftWithTypedValue(string cultureName)
    {
        await TestCultureScope.RunAsync(cultureName, async () =>
        {
            EndShiftRequest? captured = null;
            _cashShift
                .Setup(s => s.EndShiftAsync(It.IsAny<EndShiftRequest>(), It.IsAny<CancellationToken>()))
                .Callback<EndShiftRequest, CancellationToken>((request, _) => captured = request)
                .ReturnsAsync(new CashShiftResponse());

            var cut = await RenderAndShowAsync();
            cut.Find("input[type='number']").Input("10.5");
            Submit(cut);

            Assert.NotNull(captured);
            Assert.Equal(10.5m, captured!.ClosingBalance);
        });
    }

    [Fact]
    public async Task DeclaredBalance_AmbiguousCommaDecimal_IsRejectedVisibly()
    {
        await TestCultureScope.RunAsync("es-AR", async () =>
        {
            var cut = await RenderAndShowAsync();

            // "1,5" is not a canonical number-input value; an invariant parse with
            // NumberStyles.Number would close the shift with 15.
            cut.Find("input[type='number']").Input("1,5");
            Submit(cut);

            _cashShift.Verify(s => s.EndShiftAsync(It.IsAny<EndShiftRequest>(), It.IsAny<CancellationToken>()), Times.Never);

            var input = cut.Find("input[type='number']");
            Assert.Equal("true", input.GetAttribute("aria-invalid"));
            Assert.Contains("monto válido", cut.Find("[data-testid='declared-balance-error']").TextContent);
        });
    }
}
