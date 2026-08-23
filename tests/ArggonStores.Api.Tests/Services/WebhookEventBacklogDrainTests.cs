using ArggonStores.Api.Services;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Proves that a webhook event persisted as Pending by a previous process
/// (e.g. written by the fire-and-forget controller before a crash or deploy)
/// is drained by the next process boot: the real
/// <see cref="WebhookEventProcessingService"/> claims it from PostgreSQL via
/// the real <see cref="WebhookEventRepository"/> on a fresh service collection,
/// mirroring a cold start against an existing database.
/// </summary>
[Collection(PostgreSqlContainerFixture.CollectionName)]
public class WebhookEventBacklogDrainTests : IAsyncLifetime
{
    private readonly string _connectionString;
    private readonly string _databaseName;

    public WebhookEventBacklogDrainTests(PostgreSqlContainerFixture fixture)
    {
        _databaseName = $"webhook_drain_{Guid.NewGuid():N}";
        _connectionString = fixture.GetConnectionString(_databaseName);
    }

    public async Task InitializeAsync()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task ProcessPendingBatchAsync_PendingBacklogFromPreviousProcess_IsClaimedByNewProcess()
    {
        var backlogEvent = new WebhookEvent(
            Guid.NewGuid(),
            "MercadoPago",
            "drain-1",
            "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"drain-1\"}}",
            DateTime.UtcNow);

        // "Previous process": persist the pending event with an isolated context.
        await using (var seedContext = CreateContext())
        {
            seedContext.WebhookEvents.Add(backlogEvent);
            await seedContext.SaveChangesAsync();
        }

        // "Fresh process boot": brand new service collection / DI container
        // pointing at the SAME database, resolving real repository + fake processor.
        var processor = new PermanentFailureProcessor();

        var services = new ServiceCollection();
        services.AddDbContext<PosDbContext>(options => options.UseNpgsql(_connectionString));
        services.AddScoped<IWebhookEventRepository>(sp =>
        {
            var context = sp.GetRequiredService<PosDbContext>();
            return new WebhookEventRepository(context);
        });
        services.AddSingleton<IWebhookEventProcessor>(processor);

        await using var provider = services.BuildServiceProvider();
        var scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();

        var service = new WebhookEventProcessingService(
            scopeFactory,
            NullLogger<WebhookEventProcessingService>.Instance);

        await service.ProcessPendingBatchAsync(CancellationToken.None);

        // The fake processor observed the claimed event and applied MarkFailed.
        Assert.NotNull(processor.Observed);
        Assert.Equal("drain-1", processor.Observed!.ProviderReference);
        Assert.Equal(WebhookEventStatus.Failed, processor.Observed.Status);

        // The row written by the "previous process" is no longer Pending in the
        // database: it was claimed (leased) by the new process.
        await using var verificationContext = CreateContext();
        var stored = await verificationContext.WebhookEvents
            .SingleAsync(we => we.ProviderReference == "drain-1");

        Assert.NotEqual(WebhookEventStatus.Pending, stored.Status);
        Assert.NotNull(stored.LockedUntil);
    }

    private PosDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

        return new PosDbContext(options);
    }

    private sealed class PermanentFailureProcessor : IWebhookEventProcessor
    {
        private const string FailureReason = "permanent failure simulated by test";

        public WebhookEvent? Observed { get; private set; }

        public Task<WebhookEventProcessingResult> ProcessAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default)
        {
            Observed = webhookEvent;
            webhookEvent.MarkFailed(FailureReason);
            return Task.FromResult(WebhookEventProcessingResult.PermanentFailure(FailureReason));
        }
    }
}
