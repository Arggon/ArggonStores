using System.Globalization;

using Microsoft.Extensions.DependencyInjection;

using static ArggonStores.Web.Tests.Common.StorefrontTestFixtures;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// Regression coverage for bug-cart-quantity-culture-parse: the cart-line quantity input is
/// an HTML number input whose DOM value is always canonical — "." as the decimal separator,
/// no thousands separators — whatever the browser/cashier locale. Committing a typed value
/// must therefore be culture-independent (a typed "2.5" must never commit as 25 under es-AR),
/// and ambiguous text must be rejected with a visible inline error instead of being
/// reinterpreted by a locale-sensitive parse.
/// </summary>
/// <remarks>
/// Mutates the process-global <see cref="CultureInfo.CurrentCulture"/>, so it joins the
/// non-parallel <see cref="CultureSensitiveCollection"/>.
/// </remarks>
[Collection(nameof(CultureSensitiveCollection))]
public class CartQuantityInputCultureTest : BunitContext
{
    private (IRenderedComponent<Cart> Cut, Mock<ICartState> State) RenderCart(
        CartItem item,
        decimal stockCap = 100m)
    {
        var items = new List<CartItem> { item }.AsReadOnly();
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(items);
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        cartState.Setup(x => x.GetStockCap(It.IsAny<CartItem>())).Returns(stockCap);

        Services.AddSingleton(cartState.Object);

        return (Render<Cart>(), cartState);
    }

    private static void WithCulture(string cultureName, Action body)
    {
        var originalCulture = CultureInfo.CurrentCulture;
        var originalDefaultCulture = CultureInfo.DefaultThreadCurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.GetCultureInfo(cultureName).Clone();
            CultureInfo.CurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = culture;

            body();
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.DefaultThreadCurrentCulture = originalDefaultCulture;
        }
    }

    // --- Parsing the canonical DOM value: "." commits the intended quantity, never a
    // 10x/100x multiplier, under a comma-decimal locale. ---

    [Fact]
    public void QuantityInput_DotDecimal_UnderEsAr_CommitsIntendedValue()
    {
        WithCulture("es-AR", () =>
        {
            var (cut, state) = RenderCart(MakePosItem(qty: 1, stock: 100m));

            cut.Find("input[type='number']").Change("2.5");

            state.Verify(x => x.UpdateQuantity(0, 2.5m), Times.Once);
            state.Verify(x => x.UpdateQuantity(0, 25m), Times.Never);
        });
    }

    [Theory]
    [InlineData("2.5")]
    [InlineData("0.001")]
    [InlineData("1.555")]
    [InlineData("25")]
    public void QuantityInput_WeightValues_UnderEsAr_CommitParsedValue(string typed)
    {
        WithCulture("es-AR", () =>
        {
            var (cut, state) = RenderCart(MakePosItem(unitType: CartItem.UnitTypeWeight, weight: 1m, stock: 100m));

            cut.Find("input[type='number']").Change(typed);

            var expected = decimal.Parse(typed, CultureInfo.InvariantCulture);
            state.Verify(x => x.UpdateQuantity(0, expected), Times.Once);
        });
    }

    [Fact]
    public void QuantityInput_WholeNumber_UnderEsAr_CommitsAsUnits()
    {
        WithCulture("es-AR", () =>
        {
            var (cut, state) = RenderCart(MakePosItem(qty: 1, stock: 100m));

            cut.Find("input[type='number']").Change("25");

            state.Verify(x => x.UpdateQuantity(0, 25m), Times.Once);
        });
    }

    // --- Ambiguous input is rejected visibly: no mutation, inline error, aria-invalid. ---

    [Theory]
    [InlineData("es-AR")]
    [InlineData("en-US")]
    public void QuantityInput_CommaDecimal_IsRejectedVisibly_NeverMultiplied(string cultureName)
    {
        WithCulture(cultureName, () =>
        {
            var (cut, state) = RenderCart(MakePosItem(qty: 1, stock: 100m));

            cut.Find("input[type='number']").Change("1,5");

            state.Verify(x => x.UpdateQuantity(It.IsAny<int>(), It.IsAny<decimal>()), Times.Never);
            state.Verify(x => x.RemoveItem(It.IsAny<int>()), Times.Never);

            var input = cut.Find("input[type='number']");
            Assert.Equal("true", input.GetAttribute("aria-invalid"));
            Assert.Contains("Cantidad inválida", cut.Find("[data-testid='cart-qty-error']").TextContent);
        });
    }

    [Fact]
    public void QuantityInput_NonNumericText_IsRejectedVisibly()
    {
        var (cut, state) = RenderCart(MakePosItem(qty: 1, stock: 100m));

        cut.Find("input[type='number']").Change("not-a-number");

        state.Verify(x => x.UpdateQuantity(It.IsAny<int>(), It.IsAny<decimal>()), Times.Never);
        state.Verify(x => x.RemoveItem(It.IsAny<int>()), Times.Never);
        Assert.Equal("true", cut.Find("input[type='number']").GetAttribute("aria-invalid"));
    }

    [Fact]
    public void QuantityInput_OverflowingValue_IsRejectedVisibly()
    {
        var (cut, state) = RenderCart(MakePosItem(qty: 1, stock: 100m));

        // Beyond decimal range: parse fails, so this is a rejection — not a clamp or wrap.
        cut.Find("input[type='number']").Change("1e40");

        state.Verify(x => x.UpdateQuantity(It.IsAny<int>(), It.IsAny<decimal>()), Times.Never);
        Assert.Equal("true", cut.Find("input[type='number']").GetAttribute("aria-invalid"));
    }

    [Fact]
    public void QuantityInput_ValidAfterInvalid_ClearsTheVisibleError()
    {
        var (cut, state) = RenderCart(MakePosItem(qty: 1, stock: 100m));

        cut.Find("input[type='number']").Change("1,5");
        Assert.Single(cut.FindAll("[data-testid='cart-qty-error']"));

        cut.Find("input[type='number']").Change("2");

        state.Verify(x => x.UpdateQuantity(0, 2m), Times.Once);
        Assert.Empty(cut.FindAll("[data-testid='cart-qty-error']"));
        Assert.Null(cut.Find("input[type='number']").GetAttribute("aria-invalid"));
    }

    [Fact]
    public void QuantityInput_ClearedField_IsANoOp_AndClearsTheError()
    {
        var (cut, state) = RenderCart(MakePosItem(qty: 1, stock: 100m));

        cut.Find("input[type='number']").Change("1,5");
        Assert.Single(cut.FindAll("[data-testid='cart-qty-error']"));

        cut.Find("input[type='number']").Change("");

        state.Verify(x => x.UpdateQuantity(It.IsAny<int>(), It.IsAny<decimal>()), Times.Never);
        state.Verify(x => x.RemoveItem(It.IsAny<int>()), Times.Never);
        Assert.Empty(cut.FindAll("[data-testid='cart-qty-error']"));
    }

    [Fact]
    public async Task QuantityInput_InvalidLineRemoved_ClearsTheError()
    {
        var tracked = new List<CartItem> { MakePosItem(qty: 1, stock: 100m) };
        var cartState = new Mock<ICartState>();
        cartState.SetupGet(x => x.Items).Returns(() => tracked.AsReadOnly());
        cartState.SetupGet(x => x.SelectedIndex).Returns(-1);
        cartState.Setup(x => x.GetStockCap(It.IsAny<CartItem>())).Returns(100m);
        Services.AddSingleton(cartState.Object);

        var cut = Render<Cart>();
        cut.Find("input[type='number']").Change("1,5");
        Assert.Single(cut.FindAll("[data-testid='cart-qty-error']"));

        // The rejected line disappears (removed or cleared): a product re-added later
        // must not inherit the stale rejection.
        await cut.InvokeAsync(() =>
        {
            tracked.Clear();
            cartState.Raise(x => x.OnChange += null);
        });

        Assert.Empty(cut.FindAll("[data-testid='cart-qty-error']"));
    }

    [Fact]
    public void QuantityInput_StepperActionOnInvalidLine_ClearsTheError()
    {
        var (cut, _) = RenderCart(MakePosItem(qty: 1, stock: 100m));

        cut.Find("input[type='number']").Change("1,5");
        Assert.Single(cut.FindAll("[data-testid='cart-qty-error']"));

        // A committed value replaces the rejected text on the next render.
        cut.FindAll("button").First(b => b.TextContent.Trim() == "+").Click();

        Assert.Empty(cut.FindAll("[data-testid='cart-qty-error']"));
    }

    // --- The rendered input value is canonical too: the browser's number-input
    // sanitization drops a comma decimal, so displaying "1,5" would blank the field. ---

    [Theory]
    [InlineData("1.5", "1.5")]
    [InlineData("0.001", "0.001")]
    [InlineData("25", "25")]
    public void WeightItem_DisplayValue_UnderEsAr_RendersCanonicalInvariantText(string weight, string expected)
    {
        WithCulture("es-AR", () =>
        {
            var (cut, _) = RenderCart(MakePosItem(
                unitType: CartItem.UnitTypeWeight,
                weight: decimal.Parse(weight, CultureInfo.InvariantCulture),
                stock: 100m));

            Assert.Equal(expected, cut.Find("input[type='number']").GetAttribute("value"));
            Assert.DoesNotContain("1,5", cut.Markup);
        });
    }

    [Fact]
    public void UnitItem_DisplayValue_UnderEsAr_RendersWholeNumber()
    {
        WithCulture("es-AR", () =>
        {
            var (cut, _) = RenderCart(MakePosItem(qty: 3m, stock: 100m));

            Assert.Equal("3", cut.Find("input[type='number']").GetAttribute("value"));
        });
    }

    // --- Bound attributes are part of the same DOM contract: Blazor renders a boxed
    // decimal attribute with the current culture, so es-AR would emit the invalid
    // "0,01"/"89,6" for `step`/`max` and the browser would ignore them. ---

    [Fact]
    public void QuantityInput_BoundAttributes_UnderEsAr_RenderCanonicalInvariantText()
    {
        WithCulture("es-AR", () =>
        {
            var (cut, _) = RenderCart(
                MakePosItem(unitType: CartItem.UnitTypeWeight, weight: 1m, stock: 89.6m),
                stockCap: 89.6m);

            var input = cut.Find("input[type='number']");
            Assert.Equal("0.01", input.GetAttribute("step"));
            Assert.Equal("89.6", input.GetAttribute("max"));
        });
    }

    [Fact]
    public void QuantityStepper_Bounds_UnderEsAr_RenderCanonicalInvariantText()
    {
        WithCulture("es-AR", () =>
        {
            var cut = Render<QuantityStepper>(p =>
            {
                p.Add(c => c.Value, 1m);
                p.Add(c => c.Min, 0.5m);
                p.Add(c => c.Max, 89.6m);
                p.Add(c => c.InputId, "qty-stepper");
            });

            var input = cut.Find("#qty-stepper");
            Assert.Equal("0.5", input.GetAttribute("min"));
            Assert.Equal("89.6", input.GetAttribute("max"));
        });
    }
}
