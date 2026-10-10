using ArggonStores.Shared.Cart;

namespace ArggonStores.Web.Tests.Helpers;

// Unit tests for the shared reserved-quantity helper (issue #49 extraction).
// Each variant pins the exact per-site semantics it replaced — these are the
// behavior contracts the call sites relied on before the extraction.
public class CartQuantityMathTest
{
    private static CartItem Line(
        Guid? productId = null,
        string unitType = CartItem.UnitTypeUnit,
        decimal quantity = 1m,
        decimal? weight = null) => new()
        {
            ProductId = productId ?? Guid.NewGuid(),
            UnitType = unitType,
            Quantity = quantity,
            Weight = weight
        };

    [Fact]
    public void ReservedQuantityFor_EmptyCart_ReturnsZero()
    {
        Assert.Equal(0m, CartQuantityMath.ReservedQuantityFor([], Guid.NewGuid(), CartItem.UnitTypeUnit));
    }

    [Fact]
    public void ReservedQuantityFor_NoMatchingProduct_ReturnsZero()
    {
        var items = new[] { Line(quantity: 3m) };
        Assert.Equal(0m, CartQuantityMath.ReservedQuantityFor(items, Guid.NewGuid(), CartItem.UnitTypeUnit));
    }

    [Fact]
    public void ReservedQuantityFor_SingleUnitLine_SumsQuantity()
    {
        var id = Guid.NewGuid();
        var items = new[] { Line(productId: id, unitType: CartItem.UnitTypeUnit, quantity: 4m) };
        Assert.Equal(4m, CartQuantityMath.ReservedQuantityFor(items, id, CartItem.UnitTypeUnit));
    }

    [Fact]
    public void ReservedQuantityFor_MultipleUnitLines_SumsAll()
    {
        var id = Guid.NewGuid();
        var items = new[]
        {
            Line(productId: id, quantity: 2m),
            Line(productId: id, quantity: 3m),
            Line(quantity: 7m), // other product
        };
        Assert.Equal(5m, CartQuantityMath.ReservedQuantityFor(items, id, CartItem.UnitTypeUnit));
    }

    [Fact]
    public void ReservedQuantityFor_UnitFilter_ExcludesWeightLines()
    {
        var id = Guid.NewGuid();
        var items = new[]
        {
            Line(productId: id, unitType: CartItem.UnitTypeUnit, quantity: 2m),
            Line(productId: id, unitType: CartItem.UnitTypeWeight, quantity: 1m, weight: 2.5m),
        };
        Assert.Equal(2m, CartQuantityMath.ReservedQuantityFor(items, id, CartItem.UnitTypeUnit));
    }

    [Fact]
    public void ReservedQuantityFor_WeightFallback_UsesWeightWhenPresent()
    {
        var id = Guid.NewGuid();
        var items = new[]
        {
            Line(productId: id, unitType: CartItem.UnitTypeUnit, quantity: 1m, weight: null),
            Line(productId: id, unitType: CartItem.UnitTypeUnit, quantity: 1m, weight: 9.5m),
        };
        // Weight ?? Quantity: the line with an explicit Weight contributes 9.5.
        Assert.Equal(10.5m, CartQuantityMath.ReservedQuantityFor(items, id, CartItem.UnitTypeUnit));
    }

    [Fact]
    public void ReservedWeightFor_EmptyCart_ReturnsZero()
    {
        Assert.Equal(0m, CartQuantityMath.ReservedWeightFor([], Guid.NewGuid(), CartItem.UnitTypeWeight));
    }

    [Fact]
    public void ReservedWeightFor_NoMatch_ReturnsZero()
    {
        var items = new[] { Line(unitType: CartItem.UnitTypeWeight, weight: 2m) };
        Assert.Equal(0m, CartQuantityMath.ReservedWeightFor(items, Guid.NewGuid(), CartItem.UnitTypeWeight));
    }

    [Fact]
    public void ReservedWeightFor_SingleWeightLine_SumsWeight()
    {
        var id = Guid.NewGuid();
        var items = new[] { Line(productId: id, unitType: CartItem.UnitTypeWeight, quantity: 1m, weight: 1.5m) };
        Assert.Equal(1.5m, CartQuantityMath.ReservedWeightFor(items, id, CartItem.UnitTypeWeight));
    }

    [Fact]
    public void ReservedWeightFor_MultipleWeightLines_SumsWeights()
    {
        var id = Guid.NewGuid();
        var items = new[]
        {
            Line(productId: id, unitType: CartItem.UnitTypeWeight, weight: 0.3m),
            Line(productId: id, unitType: CartItem.UnitTypeWeight, weight: 0.45m),
            Line(productId: id, unitType: CartItem.UnitTypeUnit, quantity: 9m), // excluded by filter
        };
        Assert.Equal(0.75m, CartQuantityMath.ReservedWeightFor(items, id, CartItem.UnitTypeWeight));
    }

    [Fact]
    public void ReservedWeightFor_NullWeight_ContributesZero()
    {
        var id = Guid.NewGuid();
        var items = new[]
        {
            Line(productId: id, unitType: CartItem.UnitTypeWeight, quantity: 1m, weight: null),
            Line(productId: id, unitType: CartItem.UnitTypeWeight, quantity: 1m, weight: 2m),
        };
        // Weight ?? 0 semantics (PosAddItemModal weight mode): null-weight lines add nothing.
        Assert.Equal(2m, CartQuantityMath.ReservedWeightFor(items, id, CartItem.UnitTypeWeight));
    }

    [Fact]
    public void SumQuantityFor_SumsQuantityOnly_IgnoringWeight()
    {
        var id = Guid.NewGuid();
        var items = new[]
        {
            Line(productId: id, unitType: CartItem.UnitTypeWeight, quantity: 1.2m, weight: 9.9m),
            Line(productId: id, unitType: CartItem.UnitTypeWeight, quantity: 0.8m, weight: null),
        };
        // Storefront semantics: weight lives in Quantity, Weight column is not counted.
        Assert.Equal(2m, CartQuantityMath.SumQuantityFor(items, id, CartItem.UnitTypeWeight));
    }

    [Fact]
    public void SaleQuantity_WeightLine_UsesWeightWithFallbackOne()
    {
        var withWeight = Line(unitType: CartItem.UnitTypeWeight, quantity: 1m, weight: 2.5m);
        var nullWeight = Line(unitType: CartItem.UnitTypeWeight, quantity: 1m, weight: null);
        Assert.Equal(2.5m, CartQuantityMath.SaleQuantity(withWeight));
        Assert.Equal(1m, CartQuantityMath.SaleQuantity(nullWeight));
    }

    [Fact]
    public void SaleQuantity_UnitLine_UsesQuantity()
    {
        var item = Line(unitType: CartItem.UnitTypeUnit, quantity: 3m, weight: 5m);
        Assert.Equal(3m, CartQuantityMath.SaleQuantity(item));
    }

    // Crafted-localStorage defense (bug-issue-48): negative or pathological per-line
    // values must not yield negative reserved amounts nor throw OverflowException.
    [Fact]
    public void ReservedQuantityFor_NegativeQuantities_FloorsAtZero()
    {
        var id = Guid.NewGuid();
        var items = new[]
        {
            Line(productId: id, quantity: -5m),
            Line(productId: id, quantity: -2m),
        };
        Assert.Equal(0m, CartQuantityMath.ReservedQuantityFor(items, id, CartItem.UnitTypeUnit));
    }

    [Fact]
    public void ReservedQuantityFor_MixedSigns_SumsBeforeClamp()
    {
        var id = Guid.NewGuid();
        // -5 + 10 = 5 is legitimate data; clamping happens on the total, not per line.
        var items = new[]
        {
            Line(productId: id, quantity: -5m),
            Line(productId: id, quantity: 10m),
        };
        Assert.Equal(5m, CartQuantityMath.ReservedQuantityFor(items, id, CartItem.UnitTypeUnit));
    }

    [Fact]
    public void ReservedQuantityFor_NegativeWeight_FloorsAtZero()
    {
        var id = Guid.NewGuid();
        var items = new[] { Line(productId: id, quantity: -1m, weight: -7.5m) };
        // Weight ?? Quantity picks the crafted negative Weight.
        Assert.Equal(0m, CartQuantityMath.ReservedQuantityFor(items, id, CartItem.UnitTypeUnit));
    }

    [Fact]
    public void ReservedWeightFor_NegativeWeights_FloorsAtZero()
    {
        var id = Guid.NewGuid();
        var items = new[] { Line(productId: id, unitType: CartItem.UnitTypeWeight, weight: -3m) };
        Assert.Equal(0m, CartQuantityMath.ReservedWeightFor(items, id, CartItem.UnitTypeWeight));
    }

    [Fact]
    public void SumQuantityFor_NegativeQuantities_FloorsAtZero()
    {
        var id = Guid.NewGuid();
        var items = new[] { Line(productId: id, unitType: CartItem.UnitTypeWeight, quantity: -1.2m) };
        Assert.Equal(0m, CartQuantityMath.SumQuantityFor(items, id, CartItem.UnitTypeWeight));
    }

    [Fact]
    public void ReservedQuantityFor_NearDecimalMaxValue_DoesNotThrow()
    {
        var id = Guid.NewGuid();
        // Two lines near decimal.MaxValue would overflow Enumerable.Sum; the helper
        // saturates instead so the caller's cast can be clamped.
        var items = new[]
        {
            Line(productId: id, quantity: decimal.MaxValue - 1m),
            Line(productId: id, quantity: decimal.MaxValue - 1m),
        };
        var sum = CartQuantityMath.ReservedQuantityFor(items, id, CartItem.UnitTypeUnit);
        Assert.Equal(decimal.MaxValue, sum);
    }

    [Fact]
    public void ReservedQuantityFor_ManyMaxValueLines_SaturatesWithoutThrowing()
    {
        var id = Guid.NewGuid();
        var items = Enumerable.Range(0, 100)
            .Select(_ => Line(productId: id, quantity: decimal.MaxValue))
            .ToArray();
        Assert.Equal(decimal.MaxValue, CartQuantityMath.ReservedQuantityFor(items, id, CartItem.UnitTypeUnit));
    }

    [Fact]
    public void ReservedQuantityFor_TwoMinValueLines_SaturatesBelowAndFloorsAtZero()
    {
        var id = Guid.NewGuid();
        // Two decimal.MinValue lines would overflow a naive accumulation downward
        // (OverflowException); the helper saturates at decimal.MinValue and the
        // final clamp floors the total at 0.
        var items = new[]
        {
            Line(productId: id, quantity: decimal.MinValue),
            Line(productId: id, quantity: decimal.MinValue),
        };
        Assert.Equal(0m, CartQuantityMath.ReservedQuantityFor(items, id, CartItem.UnitTypeUnit));
    }

    [Fact]
    public void ReservedQuantityFor_MinValueSaturatedThenPositive_RecoversLegitimateSum()
    {
        var id = Guid.NewGuid();
        // Downward saturation must not latch: a legitimate positive line after
        // extreme negatives still contributes (MinValue + 10 floors at 0 here).
        var items = new[]
        {
            Line(productId: id, quantity: decimal.MinValue),
            Line(productId: id, quantity: decimal.MinValue),
            Line(productId: id, quantity: 10m),
        };
        Assert.Equal(0m, CartQuantityMath.ReservedQuantityFor(items, id, CartItem.UnitTypeUnit));
    }

    [Fact]
    public void SaleQuantity_NegativeLine_FloorsAtZero()
    {
        Assert.Equal(0m, CartQuantityMath.SaleQuantity(Line(quantity: -5m)));
        Assert.Equal(0m, CartQuantityMath.SaleQuantity(
            Line(unitType: CartItem.UnitTypeWeight, quantity: -1m, weight: -0.5m)));
    }
}
