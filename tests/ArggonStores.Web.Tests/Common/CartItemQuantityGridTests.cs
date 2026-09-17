namespace ArggonStores.Web.Tests.Common;

// Canonical quantity grid (task-align-weight-quantities-to-two-decimals): weight
// quantities accept up to 2 decimal places (the rule stock reception applies), unit
// quantities are whole units. CartItem.QuantityGridFor/IsWithinDecimalPlaces/SnapToGrid
// are the single source of truth shared by client entry and server validation.
public class CartItemQuantityGridTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Unit")]
    [InlineData("Weight")]
    [InlineData("Unknown")]
    public void QuantityGridFor_NeverReturnsZero(string? unitType)
    {
        var grid = CartItem.QuantityGridFor(unitType);

        Assert.NotEqual(0m, grid);
    }

    [Fact]
    public void MaxWeightDecimalPlaces_IsTwo()
    {
        Assert.Equal(2, CartItem.MaxWeightDecimalPlaces);
        Assert.Equal(0.01m, CartItem.MinWeightQuantity);
    }

    [Fact]
    public void QuantityGridFor_Weight_IsCentKilogram()
    {
        Assert.Equal(0.01m, CartItem.QuantityGridFor(CartItem.UnitTypeWeight));
    }

    [Fact]
    public void QuantityGridFor_Unit_IsOne()
    {
        Assert.Equal(1m, CartItem.QuantityGridFor(CartItem.UnitTypeUnit));
    }

    [Fact]
    public void QuantityGridFor_NullOrEmpty_DefaultsToOne()
    {
        Assert.Equal(1m, CartItem.QuantityGridFor(null));
        Assert.Equal(1m, CartItem.QuantityGridFor(string.Empty));
    }

    [Theory]
    [InlineData(0.01)]
    [InlineData(0.05)]
    [InlineData(0.12)]
    [InlineData(1.55)]
    [InlineData(1.75)]
    public void IsWithinDecimalPlaces_Weight_AcceptsUpToTwoDecimals(decimal quantity)
    {
        Assert.True(CartItem.IsWithinDecimalPlaces(quantity, CartItem.UnitTypeWeight));
    }

    [Theory]
    [InlineData(0.001)]
    [InlineData(1.555)]
    [InlineData(1.735)]
    [InlineData(0.333)]
    public void IsWithinDecimalPlaces_Weight_RejectsThreeDecimals(decimal quantity)
    {
        Assert.False(CartItem.IsWithinDecimalPlaces(quantity, CartItem.UnitTypeWeight));
    }

    [Fact]
    public void IsWithinDecimalPlaces_Unit_RequiresWholeUnits()
    {
        Assert.True(CartItem.IsWithinDecimalPlaces(3m, CartItem.UnitTypeUnit));
        Assert.False(CartItem.IsWithinDecimalPlaces(2.5m, CartItem.UnitTypeUnit));
    }

    [Theory]
    [InlineData(1.555, 1.56)]
    [InlineData(1.554, 1.55)]
    [InlineData(1.55, 1.55)]
    [InlineData(0.005, 0.01)]
    [InlineData(0.004, 0)]
    public void SnapToGrid_Weight_RoundsToTwoDecimalsAwayFromZero(decimal quantity, decimal expected)
    {
        Assert.Equal(expected, CartItem.SnapToGrid(quantity, CartItem.UnitTypeWeight));
    }

    [Fact]
    public void SnapToGrid_Unit_SnapsToWholeUnits()
    {
        Assert.Equal(3m, CartItem.SnapToGrid(2.5m, CartItem.UnitTypeUnit));
    }
}
