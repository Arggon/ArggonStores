using System.Diagnostics.Metrics;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Export;
using ArggonStores.Application.Retention;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Export;
using ArggonStores.Shared.Retention;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Npgsql;

namespace ArggonStores.Tests.Export;

public class MerchantDataExportMarkBestEffortTests
{
    private static readonly Guid StoreId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly DateTime Now = new(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);
    private const string ActorOid = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";

    [Fact]
    public async Task Export_WhenMarkerSucceeds_ReturnsDocument()
    {
        var purge = new Mock<IOperationalPurgeRepository>(MockBehavior.Strict);
        purge.Setup(p => p.MarkExportCompletedAsync(
                StoreId,
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                ActorOid,
                "staff",
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OperationalPurgeExportCompletedResult(true, Guid.NewGuid(), Now, false));

        var logger = new ListLogger<MerchantDataExportService>();
        var svc = CreateSut(purge.Object, logger);

        var result = await svc.ExportAsync(StoreId, MerchantDataExportFormat.Json, ActorOid);

        Assert.Equal("application/json; charset=utf-8", result.ContentType);
        Assert.NotEmpty(result.Content);
        Assert.Equal(StoreId, result.Document?.StoreId);
        purge.VerifyAll();
        Assert.DoesNotContain(logger.Entries, e => e.Level == LogLevel.Error);
    }

    [Fact]
    public async Task Export_WhenMarkerThrows42501_Succeeds_LogsError_AndIncrementsMeter()
    {
        var pg = new PostgresException(
            "permission denied for function purge_state_mark_export_completed",
            "ERROR",
            "ERROR",
            "42501");
        await AssertBestEffortAsync(pg, expectedSqlState: "42501");
    }

    [Fact]
    public async Task Export_WhenMarkerThrowsGenericException_Succeeds_LogsError_AndIncrementsMeter()
    {
        await AssertBestEffortAsync(new InvalidOperationException("boom-secret"), expectedSqlState: null);
    }

    [Fact]
    public async Task Export_WhenMarkerCancelled_Propagates()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var purge = new Mock<IOperationalPurgeRepository>(MockBehavior.Strict);
        purge.Setup(p => p.MarkExportCompletedAsync(
                It.IsAny<Guid>(),
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException(cts.Token));

        var logger = new ListLogger<MerchantDataExportService>();
        var svc = CreateSut(purge.Object, logger);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => svc.ExportAsync(StoreId, MerchantDataExportFormat.Json, ActorOid, cts.Token));
        Assert.DoesNotContain(logger.Entries, e => e.Level == LogLevel.Error);
    }

    private static async Task AssertBestEffortAsync(Exception thrown, string? expectedSqlState)
    {
        var measured = 0L;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == ExportMarkMeters.Name
                && instrument.Name == ExportMarkMetrics.FailedCounterName)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, measurement, _, _) =>
        {
            Interlocked.Add(ref measured, measurement);
        });
        listener.Start();

        var purge = new Mock<IOperationalPurgeRepository>(MockBehavior.Strict);
        purge.Setup(p => p.MarkExportCompletedAsync(
                StoreId,
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                ActorOid,
                "staff",
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(thrown);

        var logger = new ListLogger<MerchantDataExportService>();
        var svc = CreateSut(purge.Object, logger);

        var result = await svc.ExportAsync(StoreId, MerchantDataExportFormat.Json, ActorOid);

        Assert.Equal("application/json; charset=utf-8", result.ContentType);
        Assert.NotEmpty(result.Content);
        Assert.Equal(StoreId, result.Document?.StoreId);

        var error = Assert.Single(logger.Entries, e => e.Level == LogLevel.Error);
        Assert.Contains(StoreId.ToString(), error.Message, StringComparison.Ordinal);
        Assert.Contains("Export completion mark failed", error.Message, StringComparison.Ordinal);
        if (expectedSqlState is null)
            Assert.DoesNotContain("42501", error.Message, StringComparison.Ordinal);
        else
            Assert.Contains(expectedSqlState, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("boom-secret", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("permission denied", error.Message, StringComparison.Ordinal);
        Assert.True(measured >= 1, $"expected failed counter increment, got {measured}");
    }

    private static MerchantDataExportService CreateSut(
        IOperationalPurgeRepository purge,
        ILogger<MerchantDataExportService> logger)
    {
        var repo = new Mock<IMerchantDataExportRepository>(MockBehavior.Strict);
        repo.Setup(r => r.BuildAsync(StoreId, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MerchantDataExportDocument
            {
                ExportedAtUtc = Now,
                StoreId = StoreId,
                Store = new MerchantStoreExportRow
                {
                    Id = StoreId,
                    Name = "n",
                    Address = "a",
                    Subdomain = "s",
                    CreatedAt = DateTime.UnixEpoch,
                    UpdatedAt = DateTime.UnixEpoch,
                },
            });

        var suspendedAt = Now.AddDays(-10);
        var sub = StoreSubscription.CreateTrial(StoreId, Now.AddMonths(-4), SubscriptionPlan.SeedIds.B0);
        _ = sub.EnterAwaitingPaymentMethodEndOfTrial(suspendedAt.AddDays(-14));
        _ = sub.EnterReadOnly(suspendedAt.AddDays(-7));
        _ = sub.EnterSuspended(suspendedAt);

        var subscriptions = new Mock<IStoreSubscriptionRepository>(MockBehavior.Strict);
        subscriptions.Setup(s => s.GetByStoreIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);

        var time = new FakeTimeProvider(new DateTimeOffset(Now, TimeSpan.Zero));

        return new MerchantDataExportService(
            repo.Object,
            subscriptions.Object,
            new Mock<IStoreAccessEvaluator>(MockBehavior.Loose).Object,
            Options.Create(new BillingOptions { SubscriptionsEnabled = false }),
            Options.Create(new MerchantDataExportOptions()),
            new MerchantDataExportConcurrencyGate(1),
            purge,
            Options.Create(new RetentionOptions { OperationalPurgeDaysAfterSuspend = 90 }),
            logger,
            time);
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
