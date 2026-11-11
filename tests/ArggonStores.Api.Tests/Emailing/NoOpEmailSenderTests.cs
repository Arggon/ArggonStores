using ArggonStores.Application.Email;
using ArggonStores.Infrastructure.Emailing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Emailing;

public class NoOpEmailSenderTests
{
    [Fact]
    public async Task SendAsync_ReturnsFail_ProviderOff_NotDelivered()
    {
        var sender = new NoOpEmailSender(NullLogger<NoOpEmailSender>.Instance);

        var result = await sender.SendAsync(new EmailMessage
        {
            To = "merchant@example.com",
            Subject = "Trial ends in 7 days",
            HtmlBody = "<p>Reminder</p>",
            TextBody = "Reminder",
        });

        Assert.False(result.Succeeded);
        Assert.Equal("provider-off", result.Error);
        Assert.Null(result.ProviderMessageId);
    }

    [Fact]
    public void AddEmailSender_DefaultConfig_RegistersNoOp()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new StubHostEnvironment("Testing"));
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
        services.AddSingleton<IHostEnvironment>(new StubHostEnvironment("Testing"));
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

    [Fact]
    public async Task SendAsync_LogsMaskedTo_NotRawSubject()
    {
        var logger = new ListLogger<NoOpEmailSender>();
        var sender = new NoOpEmailSender(logger);

        await sender.SendAsync(new EmailMessage
        {
            To = "merchant@example.com",
            Subject = "Trial ends in 7 days",
            MessageType = "trial-reminder-7d",
            HtmlBody = "<p>Reminder</p>",
        });

        var entry = Assert.Single(logger.Entries, e => e.Level == LogLevel.Debug);
        Assert.Contains("m***@e***.com", entry.Message, StringComparison.Ordinal);
        Assert.Contains("trial-reminder-7d", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("merchant@example.com", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Trial ends in 7 days", entry.Message, StringComparison.Ordinal);
    }

    private sealed class StubHostEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "/";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; }
            = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }
}
