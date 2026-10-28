using ArggonStores.Infrastructure.Emailing;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Emailing;

public class EmailOptionsValidatorTests
{
    private readonly EmailOptionsValidator _validator = new();

    [Fact]
    public void Validate_DefaultOff_Succeeds_WithoutFromOrSmtp()
    {
        var result = _validator.Validate(Options.DefaultName, new EmailOptions());

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_Smtp_WithoutHost_Fails()
    {
        var options = new EmailOptions
        {
            Provider = EmailProvider.Smtp,
            FromAddress = "noreply@example.com",
            Smtp = new SmtpEmailOptions { Host = "", Port = 587 },
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("Smtp:Host", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_Smtp_WithoutFrom_Fails()
    {
        var options = new EmailOptions
        {
            Provider = EmailProvider.Smtp,
            FromAddress = "",
            Smtp = new SmtpEmailOptions { Host = "smtp.sendgrid.net", Port = 587 },
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("FromAddress", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_Smtp_WithHostAndFrom_Succeeds()
    {
        var options = new EmailOptions
        {
            Provider = EmailProvider.Smtp,
            FromAddress = "noreply@example.com",
            Smtp = new SmtpEmailOptions { Host = "smtp.sendgrid.net", Port = 587 },
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    public void Validate_Smtp_BadPort_Fails(int port)
    {
        var options = new EmailOptions
        {
            Provider = EmailProvider.Smtp,
            FromAddress = "noreply@example.com",
            Smtp = new SmtpEmailOptions { Host = "smtp.example.com", Port = port },
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("Smtp:Port", StringComparison.Ordinal));
    }
}
