using ArggonStores.Application.Email;
using Microsoft.Extensions.Configuration;
using ArggonStores.Infrastructure.Emailing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Emailing;

public class NoOpEmailSenderTests
{
    [Fact]
    public async Task SendAsync_ReturnsSuccess_WithoutThrowing()
    {
        var sender = new NoOpEmailSender(NullLogger<NoOpEmailSender>.Instance);

        var result = await sender.SendAsync(new EmailMessage
        {
            To = "merchant@example.com",
            Subject = "Trial ends in 7 days",
            HtmlBody = "<p>Reminder</p>",
            TextBody = "Reminder",
        });

        Assert.True(result.Succeeded);
        Assert.Equal("noop", result.ProviderMessageId);
        Assert.Null(result.Error);
    }

    [Fact]
    public void AddEmailSender_DefaultConfig_RegistersNoOp()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Email:Provider"] = "Off",
            })
            .Build();

        services.AddEmailSender(config);
        using var sp = services.BuildServiceProvider();

        var sender = sp.GetRequiredService<IEmailSender>();
        Assert.IsType<NoOpEmailSender>(sender);
    }

    [Fact]
    public void AddEmailSender_SmtpConfig_RegistersSmtp()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Email:Provider"] = "Smtp",
                ["Email:FromAddress"] = "noreply@example.com",
                ["Email:Smtp:Host"] = "smtp.sendgrid.net",
                ["Email:Smtp:Port"] = "587",
            })
            .Build();

        services.AddEmailSender(config);
        using var sp = services.BuildServiceProvider();

        var sender = sp.GetRequiredService<IEmailSender>();
        Assert.IsType<SmtpEmailSender>(sender);
    }
}
