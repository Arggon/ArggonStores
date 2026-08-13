using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

public class ProductBehaviorTests
{
    [Fact]
    public void ChangePrice_WithPositiveValue_SetsPrice()
    {
        var product = new Product();

        product.ChangePrice(12.50m);

        Assert.Equal(12.50m, product.Price);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void ChangePrice_WithNonPositiveValue_Throws(decimal price)
    {
        var product = new Product();

        var ex = Assert.Throws<DomainValidationException>(() => product.ChangePrice(price));

        Assert.Equal("Price must be greater than zero.", ex.Message);
        Assert.Equal(0m, product.Price);
    }

    [Fact]
    public void Activate_SetsIsActive()
    {
        var product = new Product();
        product.Deactivate();

        product.Activate();

        Assert.True(product.IsActive);
    }

    [Fact]
    public void Deactivate_SetsInactive()
    {
        var product = new Product();

        product.Deactivate();

        Assert.False(product.IsActive);
    }
}
