using ArggonStores.Application.Email;

namespace ArggonStores.Tests.Emailing;

public class EmailAddressMaskingTests
{
    [Theory]
    [InlineData("john@domain.com", "j***@d***.com")]
    [InlineData("a@b.co", "a***@b***.co")]
    [InlineData("mary@example.org", "m***@e***.org")]
    public void Mask_HidesLocalAndDomain(string input, string expected)
    {
        Assert.Equal(expected, EmailAddressMasking.Mask(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-email")]
    [InlineData("@nodomain")]
    public void Mask_Invalid_ReturnsStars(string? input)
    {
        Assert.Equal("***", EmailAddressMasking.Mask(input));
    }
}
