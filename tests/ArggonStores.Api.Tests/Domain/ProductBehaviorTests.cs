using ArggonStores.Domain.Entities;

namespace ArggonStores.Tests.Domain;

public class ProductBehaviorTests
{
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
