using ArggonStores.Infrastructure.Emailing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Emailing;

public class EmailProviderOffWarningServiceTests
{
    [Fact]
    public async Task StartAsync_OffInProduction_LogsWarning()
    {
        var logger = new ListLogger<EmailProviderOffWarningService>();
        var svc = new EmailProviderOffWarningService(
            Options.Create(new EmailOptions { Provider = EmailProvider.Off }),
            new StubHostEnvironment("Production"),
            logger);

        await svc.StartAsync(CancellationToken.None);

        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("Email:Provider is Off", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StartAsync_OffInDevelopment_DoesNotWarn()
    {
        var logger = new ListLogger<EmailProviderOffWarningService>();
        var svc = new EmailProviderOffWarningService(
            Options.Create(new EmailOptions { Provider = EmailProvider.Off }),
            new StubHostEnvironment("Development"),
            logger);

        await svc.StartAsync(CancellationToken.None);

        Assert.DoesNotContain(logger.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task StartAsync_SmtpInProduction_DoesNotWarn()
    {
        var logger = new ListLogger<EmailProviderOffWarningService>();
        var svc = new EmailProviderOffWarningService(
            Options.Create(new EmailOptions
            {
                Provider = EmailProvider.Smtp,
                FromAddress = "noreply@example.com",
                Smtp = new SmtpEmailOptions { Host = "smtp.example.com" },
            }),
            new StubHostEnvironment("Production"),
            logger);

        await svc.StartAsync(CancellationToken.None);

        Assert.DoesNotContain(logger.Entries, e => e.Level == LogLevel.Warning);
    }


    [Fact]
    public async Task StartAsync_LogInProduction_LogsWarning()
    {
        var logger = new ListLogger<EmailProviderOffWarningService>();
        var svc = new EmailProviderOffWarningService(
            Options.Create(new EmailOptions
            {
                Provider = EmailProvider.Log,
                FromAddress = "dev@localhost",
            }),
            new StubHostEnvironment("Production"),
            logger);

        await svc.StartAsync(CancellationToken.None);

        Assert.Contains(
            logger.Entries,
            e => e.Level == LogLevel.Warning && e.Message.Contains("Email:Provider is Log", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StartAsync_LogInDevelopment_DoesNotWarn()
    {
        var logger = new ListLogger<EmailProviderOffWarningService>();
        var svc = new EmailProviderOffWarningService(
            Options.Create(new EmailOptions
            {
                Provider = EmailProvider.Log,
                FromAddress = "dev@localhost",
            }),
            new StubHostEnvironment("Development"),
            logger);

        await svc.StartAsync(CancellationToken.None);

        Assert.DoesNotContain(logger.Entries, e => e.Level == LogLevel.Warning);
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
