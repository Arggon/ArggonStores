using ArggonStores.Api.Services;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ArggonStores.Tests.Services;

public class WebhookEventProcessingServiceTests
{
    private static WebhookEvent BuildClaimedWebhookEvent(int previousAttempts, string? providerReference = null, Guid? storeId = null)
    {
        var webhookEvent = new WebhookEvent(
            Guid.NewGuid(),
            "MercadoPago",
            providerReference ?? $"ref-{Guid.NewGuid():N}",
            "{}",
            DateTime.UtcNow,
            storeId);

        for (var attempt = 1; attempt <= previousAttempts; attempt++)
        {
            webhookEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));
            webhookEvent.ScheduleRetry(attempt, DateTime.UtcNow.AddMinutes(1), "transient error");
        }

        webhookEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));
        return webhookEvent;
    }

    private static (
        WebhookEventProcessingService Service,
        Mock<IWebhookEventRepository> Repository,
        Mock<IWebhookEventProcessor> Processor) CreateService(
            int? maxAttempts = null,
            TimeSpan? baseBackoff = null,
            TimeSpan? maxBackoff = null,
            int? retentionDays = null,
            ILogger<WebhookEventProcessingService>? logger = null)
    {
        var repository = new Mock<IWebhookEventRepository>();
        var processor = new Mock<IWebhookEventProcessor>();

        var serviceProvider = new Mock<IServiceProvider>();
        serviceProvider
            .Setup(p => p.GetService(typeof(IWebhookEventRepository)))
            .Returns(repository.Object);
        serviceProvider
            .Setup(p => p.GetService(typeof(IWebhookEventProcessor)))
            .Returns(processor.Object);
        // Shared TenantContext across mock scopes is fine for unit tests: each RunAs/RunAsPlatform
        // is disposed before the next (Architect M1 uses one real scope per event in production).
        serviceProvider
            .Setup(p => p.GetService(typeof(ITenantContext)))
            .Returns(new TenantContext(NullLogger<TenantContext>.Instance));

        var scope = new Mock<IServiceScope>();
        scope.Setup(s => s.ServiceProvider).Returns(serviceProvider.Object);

        var scopeFactory = new Mock<IServiceScopeFactory>();
        scopeFactory.Setup(f => f.CreateScope()).Returns(scope.Object);

        var service = new WebhookEventProcessingService(
            scopeFactory.Object,
            logger ?? NullLogger<WebhookEventProcessingService>.Instance,
            baseBackoff: baseBackoff,
            maxBackoff: maxBackoff,
            retentionCheckInterval: TimeSpan.Zero,
            maxAttempts: maxAttempts,
            retentionDays: retentionDays);

        return (service, repository, processor);
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_ClaimedEvents_ProcessesEachWithoutExtraSave()
    {
        var (service, repository, processor) = CreateService();
        var events = new List<WebhookEvent>
        {
            BuildClaimedWebhookEvent(previousAttempts: 0),
            BuildClaimedWebhookEvent(previousAttempts: 0)
        };

        repository
            .Setup(r => r.ClaimPendingAsync(It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(events);
        processor
            .Setup(p => p.ProcessAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()))
            .Callback((WebhookEvent webhookEvent, CancellationToken _) => webhookEvent.MarkProcessed())
            .ReturnsAsync(WebhookEventProcessingResult.Processed);

        await service.ProcessPendingBatchAsync(CancellationToken.None);

        processor.Verify(
            p => p.ProcessAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
        Assert.All(events, e => Assert.Equal(WebhookEventStatus.Processed, e.Status));
        repository.Verify(
            r => r.SaveOutcomeAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()),
            Times.Never);
        repository.Verify(
            r => r.ClaimPendingAsync(10, It.IsAny<DateTime>(), TimeSpan.FromMinutes(5), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_RetryableFailure_SchedulesBackoffWithinJitterBounds()
    {
        const int baseBackoffSeconds = 10;
        const int capSeconds = 60;
        var (service, repository, processor) = CreateService(
            baseBackoff: TimeSpan.FromSeconds(baseBackoffSeconds),
            maxBackoff: TimeSpan.FromSeconds(capSeconds));

        var webhookEvent = BuildClaimedWebhookEvent(previousAttempts: 2);

        repository
            .Setup(r => r.ClaimPendingAsync(It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([webhookEvent]);
        processor
            .Setup(p => p.ProcessAsync(webhookEvent, It.IsAny<CancellationToken>()))
            .ReturnsAsync(WebhookEventProcessingResult.RetryableFailure("upstream timeout"));

        var before = DateTime.UtcNow;
        await service.ProcessPendingBatchAsync(CancellationToken.None);
        var upperBound = before.AddSeconds(capSeconds + 1);

        Assert.Equal(WebhookEventStatus.Pending, webhookEvent.Status);
        Assert.Equal(3, webhookEvent.RetryCount);
        Assert.Equal("upstream timeout", webhookEvent.LastError);
        Assert.NotNull(webhookEvent.NextRetryAt);
        Assert.InRange(webhookEvent.NextRetryAt!.Value, before, upperBound);
        repository.Verify(
            r => r.SaveOutcomeAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_RetryExceedsMaxAttempts_DeadLettersInsteadOfScheduling()
    {
        var (service, repository, processor) = CreateService(maxAttempts: 10);
        var webhookEvent = BuildClaimedWebhookEvent(previousAttempts: 9);

        repository
            .Setup(r => r.ClaimPendingAsync(It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([webhookEvent]);
        processor
            .Setup(p => p.ProcessAsync(webhookEvent, It.IsAny<CancellationToken>()))
            .ReturnsAsync(WebhookEventProcessingResult.RetryableFailure("still failing"));

        await service.ProcessPendingBatchAsync(CancellationToken.None);

        Assert.Equal(WebhookEventStatus.Failed, webhookEvent.Status);
        Assert.Null(webhookEvent.NextRetryAt);
        Assert.Contains("Exceeded max attempts", webhookEvent.LastError);
        repository.Verify(
            r => r.SaveOutcomeAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_PermanentFailure_DoesNotSaveOrSchedule()
    {
        var (service, repository, processor) = CreateService();
        var webhookEvent = BuildClaimedWebhookEvent(previousAttempts: 0);

        repository
            .Setup(r => r.ClaimPendingAsync(It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([webhookEvent]);
        processor
            .Setup(p => p.ProcessAsync(webhookEvent, It.IsAny<CancellationToken>()))
            .Callback(() => webhookEvent.MarkFailed("unmapped status"))
            .ReturnsAsync(WebhookEventProcessingResult.PermanentFailure("unmapped status"));

        await service.ProcessPendingBatchAsync(CancellationToken.None);

        Assert.Equal(WebhookEventStatus.Failed, webhookEvent.Status);
        Assert.Null(webhookEvent.NextRetryAt);
        repository.Verify(
            r => r.SaveOutcomeAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_SuccessfulEvent_LogsClaimedAndProcessedTrailWithProviderReference()
    {
        var logger = new CapturingLogger();
        var (service, repository, processor) = CreateService(logger: logger);
        const string providerReference = "trail-ref-123";
        var webhookEvent = BuildClaimedWebhookEvent(previousAttempts: 0, providerReference);

        repository
            .Setup(r => r.ClaimPendingAsync(It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([webhookEvent]);
        processor
            .Setup(p => p.ProcessAsync(webhookEvent, It.IsAny<CancellationToken>()))
            .Callback((WebhookEvent claimedEvent, CancellationToken _) => claimedEvent.MarkProcessed())
            .ReturnsAsync(WebhookEventProcessingResult.Processed);

        await service.ProcessPendingBatchAsync(CancellationToken.None);

        Assert.Contains(logger.Entries, entry => entry.StartsWith("Claimed 1 webhook events"));
        Assert.Contains(logger.Entries, entry => entry.Contains(providerReference) && entry.Contains("processed"));
    }

    private sealed class CapturingLogger : ILogger<WebhookEventProcessingService>
    {
        public List<string> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add(formatter(state, exception));
        }
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_RetentionSweep_InvokesPurgeWithRetentionCutoff()
    {
        const int retentionDays = 30;
        var (service, repository, _) = CreateService(retentionDays: retentionDays);

        repository
            .Setup(r => r.ClaimPendingAsync(It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var before = DateTime.UtcNow;
        await service.ProcessPendingBatchAsync(CancellationToken.None);

        repository.Verify(
            r => r.DeleteProcessedOlderThanAsync(
                It.Is<DateTime>(cutoff => cutoff >= before.AddDays(-retentionDays) && cutoff <= DateTime.UtcNow.AddDays(-retentionDays)),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_CreatesNewDiScopePerClaimedEvent()
    {
        // Architect M1: claim scope + one scope per event + purge scope (retentionCheckInterval = 0).
        var repository = new Mock<IWebhookEventRepository>();
        var processor = new Mock<IWebhookEventProcessor>();
        processor
            .Setup(p => p.ProcessAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()))
            .Callback((WebhookEvent webhookEvent, CancellationToken _) => webhookEvent.MarkProcessed())
            .ReturnsAsync(WebhookEventProcessingResult.Processed);
        repository
            .Setup(r => r.SaveOutcomeAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var storeA = Guid.NewGuid();
        var storeB = Guid.NewGuid();
        var events = new List<WebhookEvent>
        {
            BuildClaimedWebhookEvent(0, storeId: storeA),
            BuildClaimedWebhookEvent(0, storeId: storeB),
        };
        repository
            .Setup(r => r.ClaimPendingAsync(It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(events);

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        var serviceProvider = new Mock<IServiceProvider>();
        serviceProvider.Setup(p => p.GetService(typeof(IWebhookEventRepository))).Returns(repository.Object);
        serviceProvider.Setup(p => p.GetService(typeof(IWebhookEventProcessor))).Returns(processor.Object);
        serviceProvider.Setup(p => p.GetService(typeof(ITenantContext))).Returns(tenant);

        var scope = new Mock<IServiceScope>();
        scope.Setup(s => s.ServiceProvider).Returns(serviceProvider.Object);

        var createCount = 0;
        var scopeFactory = new Mock<IServiceScopeFactory>();
        scopeFactory.Setup(f => f.CreateScope()).Returns(() =>
        {
            createCount++;
            return scope.Object;
        });

        var service = new WebhookEventProcessingService(
            scopeFactory.Object,
            NullLogger<WebhookEventProcessingService>.Instance,
            retentionCheckInterval: TimeSpan.Zero);

        await service.ProcessPendingBatchAsync(CancellationToken.None);

        // claim + 2 events + purge
        Assert.Equal(4, createCount);
        processor.Verify(p => p.ProcessAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

}

public class WebhookEventRepositoryRetentionTests : IClassFixture<PostgreSqlDatabaseFixture<WebhookEventRepositoryRetentionTests>>
{
    private readonly PostgreSqlDatabaseFixture<WebhookEventRepositoryRetentionTests> _fixture;

    public WebhookEventRepositoryRetentionTests(PostgreSqlDatabaseFixture<WebhookEventRepositoryRetentionTests> fixture)
    {
        _fixture = fixture;
    }

    private static WebhookEvent BuildEvent(string reference, WebhookEventStatus finalStatus, DateTime? processedAt)
    {
        var webhookEvent = new WebhookEvent(Guid.NewGuid(), "MercadoPago", reference, "{}", DateTime.UtcNow);
        webhookEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));

        if (finalStatus == WebhookEventStatus.Processed)
        {
            webhookEvent.MarkProcessed();
            typeof(WebhookEvent).GetProperty(nameof(WebhookEvent.ProcessedAt))!
                .SetValue(webhookEvent, processedAt);
        }
        else
        {
            webhookEvent.MarkFailed("permanent error");
        }

        return webhookEvent;
    }

    [Fact]
    public async Task DeleteProcessedOlderThanAsync_DeletesOnlyAgedProcessedEvents()
    {
        await using var scope = await _fixture.BeginScopeAsync();
        await using var context = scope.CreateContext();

        var agedProcessed = BuildEvent("aged-processed", WebhookEventStatus.Processed, DateTime.UtcNow.AddDays(-31));
        var recentProcessed = BuildEvent("recent-processed", WebhookEventStatus.Processed, DateTime.UtcNow.AddDays(-1));
        var failed = BuildEvent("failed", WebhookEventStatus.Failed, null);

        context.WebhookEvents.AddRange(agedProcessed, recentProcessed, failed);
        await context.SaveChangesAsync();

        var repository = new WebhookEventRepository(context);
        var deleted = await repository.DeleteProcessedOlderThanAsync(DateTime.UtcNow.AddDays(-30));

        Assert.Equal(1, deleted);
        var remaining = await context.WebhookEvents.AsNoTracking().ToListAsync();
        Assert.Equal(
            new HashSet<string> { "recent-processed", "failed" },
            remaining.Select(e => e.ProviderReference).ToHashSet());
    }
}
