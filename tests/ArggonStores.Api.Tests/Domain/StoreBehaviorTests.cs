using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

public class StoreBehaviorTests
{
    [Fact]
    public void UpdateDetails_WithValidValues_SetsFields()
    {
        var store = new Store();

        store.UpdateDetails("Main Store", "123 Main St", "main");

        Assert.Equal("Main Store", store.Name);
        Assert.Equal("123 Main St", store.Address);
        Assert.Equal("main", store.Subdomain);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UpdateDetails_WithEmptyName_Throws(string? name)
    {
        var store = new Store();

        var ex = Assert.Throws<DomainValidationException>(() => store.UpdateDetails(name!, "123 Main St", "main"));

        Assert.Equal("Store name is required.", ex.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UpdateDetails_WithEmptyAddress_Throws(string? address)
    {
        var store = new Store();

        var ex = Assert.Throws<DomainValidationException>(() => store.UpdateDetails("Main Store", address!, "main"));

        Assert.Equal("Store address is required.", ex.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UpdateDetails_WithEmptySubdomain_Throws(string? subdomain)
    {
        var store = new Store();

        var ex = Assert.Throws<DomainValidationException>(() => store.UpdateDetails("Main Store", "123 Main St", subdomain!));

        Assert.Equal("Store subdomain is required.", ex.Message);
    }

    [Fact]
    public void UpdateDetails_WithInvalidSubdomain_LeavesStateUnchanged()
    {
        var store = new Store();
        store.UpdateDetails("Main Store", "123 Main St", "main");

        Assert.Throws<DomainValidationException>(() => store.UpdateDetails("Other", "Other Address", " "));

        Assert.Equal("Main Store", store.Name);
        Assert.Equal("123 Main St", store.Address);
        Assert.Equal("main", store.Subdomain);
    }
}
