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

    // ── Update: FooterMessage ─────────────────────────────────────────

    private static Store CreateStore() =>
        new(Guid.NewGuid(), "Main Store", "123 Main St", null, null, null, null, null, null, "main", DateTime.UtcNow);

    [Fact]
    public void Update_WithFooterMessage_SetsFooterMessage()
    {
        var store = CreateStore();

        store.Update(null, null, null, null, null, null, null, null, null, "Gracias por su compra");

        Assert.Equal("Gracias por su compra", store.FooterMessage);
    }

    [Fact]
    public void Update_WithEmptyFooterMessage_LeavesFooterMessageUnchanged()
    {
        var store = CreateStore();
        store.Update(null, null, null, null, null, null, null, null, null, "Gracias por su compra");

        store.Update(null, null, null, null, null, null, null, null, null, null);

        Assert.Equal("Gracias por su compra", store.FooterMessage);
    }

    [Fact]
    public void Update_WithFooterMessageOver500Chars_Throws()
    {
        var store = CreateStore();

        var ex = Assert.Throws<DomainValidationException>(() =>
            store.Update(null, null, null, null, null, null, null, null, null, new string('x', 501)));

        Assert.Equal("Store footer message must be at most 500 characters long.", ex.Message);
        Assert.Null(store.FooterMessage);
    }
}
