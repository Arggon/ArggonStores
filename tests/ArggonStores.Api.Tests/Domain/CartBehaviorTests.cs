using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

public class CartBehaviorTests
{
    [Fact]
    public void UpdateQuantity_WithPositiveValue_SetsQuantity()
    {
        var item = new EcommerceCartItem();

        item.UpdateQuantity(3m);

        Assert.Equal(3m, item.Quantity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void UpdateQuantity_WithNonPositiveValue_Throws(decimal quantity)
    {
        var item = new EcommerceCartItem();

        var ex = Assert.Throws<DomainValidationException>(() => item.UpdateQuantity(quantity));

        Assert.Equal("Quantity must be greater than zero.", ex.Message);
        Assert.Equal(0m, item.Quantity);
    }
}
