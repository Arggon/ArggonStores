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
            Smtp = new SmtpEmailOptions { Host = "smtp.example.com", Port = 587 },
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("FromAddress", StringComparison.Ordinal));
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

    [Theory]
    [InlineData(0)]
    [InlineData(301)]
    public void Validate_Smtp_BadTimeout_Fails(int timeoutSeconds)
    {
        var options = new EmailOptions
        {
            Provider = EmailProvider.Smtp,
            FromAddress = "noreply@example.com",
            Smtp = new SmtpEmailOptions { Host = "smtp.example.com", Port = 587, TimeoutSeconds = timeoutSeconds },
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("TimeoutSeconds", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_Smtp_UsernameWithoutStartTls_Fails()
    {
        var options = new EmailOptions
        {
            Provider = EmailProvider.Smtp,
            FromAddress = "noreply@example.com",
            Smtp = new SmtpEmailOptions
            {
                Host = "smtp.example.com",
                Port = 587,
                UseStartTls = false,
                Username = "apikey",
                Password = "secret",
            },
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("UseStartTls", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_Smtp_UsernameWithoutPassword_Fails()
    {
        var options = new EmailOptions
        {
            Provider = EmailProvider.Smtp,
            FromAddress = "noreply@example.com",
            Smtp = new SmtpEmailOptions
            {
                Host = "smtp.example.com",
                Port = 587,
                Username = "apikey",
                Password = null,
            },
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Contains(
            result.Failures!,
            f => f.Contains("Username", StringComparison.Ordinal) && f.Contains("Password", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_Smtp_PasswordWithoutUsername_Fails()
    {
        var options = new EmailOptions
        {
            Provider = EmailProvider.Smtp,
            FromAddress = "noreply@example.com",
            Smtp = new SmtpEmailOptions
            {
                Host = "smtp.example.com",
                Port = 587,
                Username = null,
                Password = "secret",
            },
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Contains(
            result.Failures!,
            f => f.Contains("Username", StringComparison.Ordinal) && f.Contains("Password", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_Smtp_AnonymousWithoutStartTls_Succeeds()
    {
        // No credentials: STARTTLS off is allowed (e.g. local open relay in Development).
        var options = new EmailOptions
        {
            Provider = EmailProvider.Smtp,
            FromAddress = "noreply@example.com",
            Smtp = new SmtpEmailOptions
            {
                Host = "localhost",
                Port = 25,
                UseStartTls = false,
            },
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_Smtp_UsernameWithStartTlsAndPassword_Succeeds()
    {
        var options = new EmailOptions
        {
            Provider = EmailProvider.Smtp,
            FromAddress = "noreply@example.com",
            Smtp = new SmtpEmailOptions
            {
                Host = "smtp.sendgrid.net",
                Port = 587,
                UseStartTls = true,
                Username = "apikey",
                Password = "secret",
            },
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_Log_WithFrom_Succeeds_WithoutSmtp()
    {
        var options = new EmailOptions
        {
            Provider = EmailProvider.Log,
            FromAddress = "dev@localhost",
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_Log_WithoutFrom_Fails()
    {
        var options = new EmailOptions
        {
            Provider = EmailProvider.Log,
            FromAddress = "",
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("FromAddress", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_Acs_WithEndpoint_Succeeds()
    {
        var options = new EmailOptions
        {
            Provider = EmailProvider.Acs,
            FromAddress = "noreply@arggon.example",
            Acs = new AcsEmailOptions { Endpoint = "https://example.communication.azure.com/" },
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_Acs_WithoutEndpoint_Fails()
    {
        var options = new EmailOptions
        {
            Provider = EmailProvider.Acs,
            FromAddress = "noreply@arggon.example",
            Acs = new AcsEmailOptions { Endpoint = "" },
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("Acs:Endpoint", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_Acs_WithoutFrom_Fails()
    {
        var options = new EmailOptions
        {
            Provider = EmailProvider.Acs,
            FromAddress = "",
            Acs = new AcsEmailOptions { Endpoint = "https://example.communication.azure.com/" },
        };

        var result = _validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains("FromAddress", StringComparison.Ordinal));
    }
}
