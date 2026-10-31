using ArggonStores.Application.Email;
using ArggonStores.Infrastructure.Emailing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Emailing;

public class LoggingEmailSenderTests
{
    [Fact]
    public async Task SendAsync_LogsEnvelope_AndReturnsSuccess()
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
            HtmlBody = "<p>Reminder</p>",
            TextBody = "Reminder",
        });

        Assert.True(result.Succeeded);
        Assert.Equal("log", result.ProviderMessageId);
        Assert.Contains(
            logger.Entries,
            e => e.Level == LogLevel.Information
                 && e.Message.Contains("Provider=Log", StringComparison.Ordinal)
                 && e.Message.Contains("merchant@example.com", StringComparison.Ordinal)
                 && e.Message.Contains("Trial ends in 7 days", StringComparison.Ordinal));
    }

    [Fact]
    public void AddEmailSender_LogConfig_RegistersLoggingSender()
    {
        var services = new ServiceCollection();
        services.AddLogging();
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
