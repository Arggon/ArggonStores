namespace ArggonStores.Web.Tests.Common;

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

    public static TheoryData<decimal> WeightWithinTwoDecimalsData =>
    [
        0.01m,
        0.05m,
        0.12m,
        1.55m,
        1.75m,
    ];

    public static TheoryData<decimal> WeightThreeDecimalsData =>
    [
        0.001m,
        1.555m,
        1.735m,
        0.333m,
    ];

    public static TheoryData<decimal, decimal> SnapToGridWeightData => new()
    {
        { 1.555m, 1.56m },
        { 1.554m, 1.55m },
        { 1.55m, 1.55m },
        { 0.005m, 0.01m },
        { 0.004m, 0m },
    };

    [Theory]
    [MemberData(nameof(WeightWithinTwoDecimalsData))]
    public void IsWithinDecimalPlaces_Weight_AcceptsUpToTwoDecimals(decimal quantity)
    {
        Assert.True(CartItem.IsWithinDecimalPlaces(quantity, CartItem.UnitTypeWeight));
    }

    [Theory]
    [MemberData(nameof(WeightThreeDecimalsData))]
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
    [MemberData(nameof(SnapToGridWeightData))]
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
