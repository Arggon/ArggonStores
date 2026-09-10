namespace ArggonStores.Web.Tests.Common;

public class CartItemQuantityStepTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Unit")]
    [InlineData("Weight")]
    [InlineData("Unknown")]
    public void QuantityStepFor_NeverReturnsZero(string? unitType)
    {
        var step = CartItem.QuantityStepFor(unitType);

        Assert.NotEqual(0m, step);
    }

    [Fact]
    public void QuantityStepFor_Weight_IsTenthKilogram()
    {
        Assert.Equal(0.1m, CartItem.QuantityStepFor(CartItem.UnitTypeWeight));
    }

    [Fact]
    public void QuantityStepFor_Unit_IsOne()
    {
        Assert.Equal(1m, CartItem.QuantityStepFor(CartItem.UnitTypeUnit));
    }

    [Fact]
    public void QuantityStepFor_NullOrEmpty_DefaultsToOne()
    {
        Assert.Equal(1m, CartItem.QuantityStepFor(null));
        Assert.Equal(1m, CartItem.QuantityStepFor(string.Empty));
    }
}
