using ArggonStores.Infrastructure.Emailing;

namespace ArggonStores.Tests.Emailing;

public class EmailLogRedactionTests
{
    [Theory]
    [InlineData("john@domain.com", "j***@d***.com")]
    [InlineData("merchant@example.com", "m***@e***.com")]
    [InlineData("a@b.co.uk", "a***@b***.co.uk")]
    public void MaskEmail_MasksLocalAndDomain(string input, string expected)
    {
        Assert.Equal(expected, EmailLogRedaction.MaskEmail(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-email")]
    [InlineData("@nodomain")]
    [InlineData("nolocal@")]
    public void MaskEmail_Invalid_ReturnsStars(string? input)
    {
        Assert.Equal("***", EmailLogRedaction.MaskEmail(input));
    }

    [Fact]
    public void MessageTypeOrUnspecified_Blank_ReturnsUnspecified()
    {
        Assert.Equal(EmailLogRedaction.UnspecifiedMessageType, EmailLogRedaction.MessageTypeOrUnspecified(null));
        Assert.Equal(EmailLogRedaction.UnspecifiedMessageType, EmailLogRedaction.MessageTypeOrUnspecified("  "));
    }

    [Fact]
    public void MessageTypeOrUnspecified_TrimmedValue()
    {
        Assert.Equal("trial-reminder-7d", EmailLogRedaction.MessageTypeOrUnspecified(" trial-reminder-7d "));
    }
}
