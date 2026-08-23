using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Data;

/// <summary>
/// PostgreSQL-backed tests for <see cref="WebhookEventRepository.ClaimPendingAsync"/>,
/// proving that concurrent claims (design D3, FOR UPDATE SKIP LOCKED) never hand
/// the same row to two workers and that lease-expired Processing rows are
/// reclaimed. EF InMemory does not support raw SQL locking semantics, so these
/// run against a real PostgreSQL instance (shared "postgres" collection fixture).
/// </summary>
[Collection(PostgreSqlContainerFixture.CollectionName)]
public class WebhookEventClaimPostgreSqlTests : IAsyncLifetime
{
    private readonly string _connectionString;
    private readonly string _databaseName;

    public WebhookEventClaimPostgreSqlTests(PostgreSqlContainerFixture fixture)
    {
        _databaseName = $"webhook_claim_{Guid.NewGuid():N}";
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
    public async Task ClaimPendingAsync_ConcurrentClaims_EachEventClaimedExactlyOnce()
    {
        const int seedCount = 6;
        var seededIds = new List<Guid>(seedCount);
        await using (var seedContext = CreateContext())
        {
            for (var i = 0; i < seedCount; i++)
            {
                var webhookEvent = NewWebhookEvent($"seed-{i}");
                seededIds.Add(webhookEvent.Id);
                seedContext.WebhookEvents.Add(webhookEvent);
            }

            await seedContext.SaveChangesAsync();
        }

        var firstClaimsTask = Task.Run(async () =>
        {
            await using var context = CreateContext();
            var repository = new WebhookEventRepository(context);
            return await repository.ClaimPendingAsync(3, DateTime.UtcNow, TimeSpan.FromMinutes(5));
        });

        var secondClaimsTask = Task.Run(async () =>
        {
            await using var context = CreateContext();
            var repository = new WebhookEventRepository(context);
            return await repository.ClaimPendingAsync(3, DateTime.UtcNow, TimeSpan.FromMinutes(5));
        });

        await Task.WhenAll(firstClaimsTask, secondClaimsTask);
        var firstClaims = await firstClaimsTask;
        var secondClaims = await secondClaimsTask;

        Assert.Equal(3, firstClaims.Count);
        Assert.Equal(3, secondClaims.Count);

        var allClaimedIds = firstClaims.Select(we => we.Id)
            .Concat(secondClaims.Select(we => we.Id))
            .ToList();

        Assert.Equal(seedCount, allClaimedIds.Count);
        Assert.Equal(seededIds.Count, allClaimedIds.Distinct().Count());
        Assert.Empty(allClaimedIds.Except(seededIds));
        Assert.Equal(seededIds.OrderBy(id => id), allClaimedIds.Distinct().OrderBy(id => id));
    }

    [Fact]
    public async Task ClaimPendingAsync_ExpiredProcessingLeaseIsReclaimed_ActiveLeaseIsNot()
    {
        var expiredLease = NewWebhookEvent("expired-lease");
        expiredLease.MarkProcessing(DateTime.UtcNow.AddMinutes(10));
        var activeLease = NewWebhookEvent("active-lease");
        activeLease.MarkProcessing(DateTime.UtcNow.AddMinutes(10));

        await using (var seedContext = CreateContext())
        {
            seedContext.WebhookEvents.AddRange(expiredLease, activeLease);
            await seedContext.SaveChangesAsync();

            await seedContext.WebhookEvents
                .Where(we => we.Id == expiredLease.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(we => we.LockedUntil, DateTime.UtcNow.AddMinutes(-1)));
        }

        IReadOnlyList<WebhookEvent> claimed;
        await using (var claimContext = CreateContext())
        {
            var repository = new WebhookEventRepository(claimContext);
            claimed = await repository.ClaimPendingAsync(10, DateTime.UtcNow, TimeSpan.FromMinutes(5));
        }

        var reclaimed = Assert.Single(claimed);
        Assert.Equal(expiredLease.Id, reclaimed.Id);

        await using var verificationContext = CreateContext();
        var storedExpired = await verificationContext.WebhookEvents.SingleAsync(we => we.Id == expiredLease.Id);
        var storedActive = await verificationContext.WebhookEvents.SingleAsync(we => we.Id == activeLease.Id);

        Assert.Equal(WebhookEventStatus.Processing, storedExpired.Status);
        Assert.True(storedExpired.LockedUntil > DateTime.UtcNow);
        Assert.Equal(activeLease.LockedUntil!.Value, storedActive.LockedUntil!.Value, TimeSpan.FromMilliseconds(1));
        Assert.Equal(WebhookEventStatus.Processing, storedActive.Status);
    }

    [Fact]
    public async Task ClaimPendingAsync_BackoffNotYetDue_IsSkipped_DueEventIsClaimed()
    {
        // Drive the state machine so the backoff event ends Pending with a
        // future NextRetryAt (setters are private, like production would leave it).
        var backoffEvent = NewWebhookEvent("backoff-future");
        backoffEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(10));
        backoffEvent.ScheduleRetry(1, DateTime.UtcNow.AddMinutes(5), "transient error");

        var dueEvent = NewWebhookEvent("due-null-retry");

        await using (var seedContext = CreateContext())
        {
            seedContext.WebhookEvents.AddRange(backoffEvent, dueEvent);
            await seedContext.SaveChangesAsync();
        }

        IReadOnlyList<WebhookEvent> claimed;
        await using (var claimContext = CreateContext())
        {
            var repository = new WebhookEventRepository(claimContext);
            claimed = await repository.ClaimPendingAsync(10, DateTime.UtcNow, TimeSpan.FromMinutes(5));
        }

        var onlyClaimed = Assert.Single(claimed);
        Assert.Equal(dueEvent.Id, onlyClaimed.Id);

        await using var verificationContext = CreateContext();
        var storedBackoff = await verificationContext.WebhookEvents.SingleAsync(we => we.Id == backoffEvent.Id);

        Assert.Equal(WebhookEventStatus.Pending, storedBackoff.Status);
        Assert.NotNull(storedBackoff.NextRetryAt);
        Assert.True(storedBackoff.NextRetryAt > DateTime.UtcNow, "Backoff event's NextRetryAt should still be in the future.");
        Assert.Null(storedBackoff.LockedUntil);
    }

    private PosDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

        return new PosDbContext(options);
    }

    private static WebhookEvent NewWebhookEvent(string providerReference) =>
        new(Guid.NewGuid(), "MercadoPago", providerReference, "{\"id\":\"" + providerReference + "\"}", DateTime.UtcNow);
}
