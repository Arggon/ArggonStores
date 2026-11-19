using ArggonStores.Application.Email;
using ArggonStores.Infrastructure.Emailing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Emailing;

public class LoggingEmailSenderTests
{
    [Fact]
    public async Task SendAsync_LogsMaskedEnvelope_NotRawToOrSubject()
    {
        var logger = new ListLogger<LoggingEmailSender>();
        var sender = new LoggingEmailSender(
            Options.Create(new EmailOptions
            {
                Provider = EmailProvider.Log,
                FromAddress = "dev@localhost",
            }),
            logger);

        var result = await sender.SendAsync(new EmailMessage
        {
            To = "merchant@example.com",
            Subject = "Trial ends in 7 days",
            MessageType = "trial-reminder-7d",
            HtmlBody = "<p>Reminder</p>",
            TextBody = "Reminder",
        });

        Assert.False(result.Succeeded);
        Assert.Equal("provider-log", result.Error);
        Assert.Null(result.ProviderMessageId);

        var entry = Assert.Single(logger.Entries, e => e.Level == LogLevel.Information);
        Assert.Contains("Provider=Log", entry.Message, StringComparison.Ordinal);
        Assert.Contains("m***@e***.com", entry.Message, StringComparison.Ordinal);
        Assert.Contains("trial-reminder-7d", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("merchant@example.com", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Trial ends in 7 days", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddEmailSender_LogConfig_RegistersLoggingSender()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new StubHostEnvironment("Development"));
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Email:Provider"] = "Log",
                ["Email:FromAddress"] = "dev@localhost",
            })
            .Build();

        services.AddEmailSender(config);
        using var sp = services.BuildServiceProvider();

        var sender = sp.GetRequiredService<IEmailSender>();
        Assert.IsType<LoggingEmailSender>(sender);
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
