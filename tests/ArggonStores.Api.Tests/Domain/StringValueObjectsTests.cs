using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.ValueObjects;

namespace ArggonStores.Tests.Domain;

public class EmailTests
{
    [Fact]
    public void Email_Null_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new Email(null!));
    }

    [Fact]
    public void Email_Empty_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new Email(""));
    }

    [Fact]
    public void Email_MissingAtSymbol_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new Email("user.example.com"));
    }

    [Fact]
    public void Email_MissingDomain_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new Email("user@example"));
    }

    [Fact]
    public void Email_InvalidFormat_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new Email("user name@example.com"));
    }

    [Fact]
    public void Email_Valid_AcceptsAndExposesValue()
    {
        var email = new Email("user@example.com");

        Assert.Equal("user@example.com", email.Value);
    }

    [Fact]
    public void Email_ValidWithSubdomainAndTag_Accepts()
    {
        var email = new Email("user.name+tag@sub.example.co");

        Assert.Equal("user.name+tag@sub.example.co", email.Value);
    }
}

public class PhoneTests
{
    [Fact]
    public void Phone_Null_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new Phone(null!));
    }

    [Fact]
    public void Phone_Empty_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new Phone(""));
    }

    [Fact]
    public void Phone_Garbage_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new Phone("not a phone"));
    }

    [Fact]
    public void Phone_ValidDigits_AcceptsAndExposesValue()
    {
        var phone = new Phone("1234567");

        Assert.Equal("1234567", phone.Value);
    }

    [Fact]
    public void Phone_ValidWithCountryCodeAndFormatting_Accepts()
    {
        var phone = new Phone("+1 (555) 123-4567");

        Assert.Equal("+1 (555) 123-4567", phone.Value);
    }

    [Theory]
    [InlineData("()()()()")]
    [InlineData("-------")]
    [InlineData("  --  -- ")]
    public void Phone_NoDigits_ThrowsDomainValidationException(string value)
    {
        Assert.Throws<DomainValidationException>(() => new Phone(value));
    }
}
