using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

public class StoreCustomerTests
{
    [Fact]
    public void Constructor_TrimsAndNormalizes()
    {
        var c = new StoreCustomer(Guid.NewGuid(), Guid.NewGuid(), "  Ana  ", " 30.123.456 ", " ANA@Mail.com ", " ", null);
        Assert.Equal("Ana", c.FullName);
        Assert.Equal("30.123.456", c.DocumentNumber);
        Assert.Equal("ana@mail.com", c.Email);
        Assert.Null(c.Phone);
    }

    [Theory]
    [InlineData("", null, null)]
    [InlineData("Ana", "ABC123", null)]
    [InlineData("Ana", null, "sin-arroba")]
    public void InvalidData_Throws(string name, string? doc, string? email)
        => Assert.Throws<DomainValidationException>(() => new StoreCustomer(Guid.NewGuid(), Guid.NewGuid(), name, doc, email, null, null));

    [Fact]
    public void EmptyStore_Throws()
        => Assert.Throws<DomainValidationException>(() => new StoreCustomer(Guid.NewGuid(), Guid.Empty, "Ana", null, null, null, null));
}
