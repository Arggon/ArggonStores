using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Data;

/// <summary>
/// PostgreSQL-backed tests for the WebhookEvents unique dedup index
/// <c>IX_WebhookEvents_Provider_ProviderReference</c>. EF InMemory does not
/// enforce relational unique indexes, so insert-first deduplication (design D2)
/// must be proven against a real PostgreSQL instance (shared "postgres"
/// collection fixture).
/// </summary>
[Collection(PostgreSqlContainerFixture.CollectionName)]
public class WebhookEventUniqueIndexTests : IAsyncLifetime
{
    private readonly string _connectionString;
    private readonly string _databaseName;

    public WebhookEventUniqueIndexTests(PostgreSqlContainerFixture fixture)
    {
        _databaseName = $"webhook_events_{Guid.NewGuid():N}";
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
    public async Task SaveChanges_DuplicateProviderAndReference_ThrowsDbUpdateException()
    {
        var first = NewWebhookEvent("12345");
        var duplicate = NewWebhookEvent("12345");

        await using (var context = CreateContext())
        {
            context.WebhookEvents.Add(first);
            await context.SaveChangesAsync();
        }

        await using (var context = CreateContext())
        {
            context.WebhookEvents.Add(duplicate);

            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task SaveChanges_SameProviderDifferentReference_InsertsSuccessfully()
    {
        var first = NewWebhookEvent("12345");
        var second = NewWebhookEvent("67890");

        await using (var context = CreateContext())
        {
            context.WebhookEvents.AddRange(first, second);
            await context.SaveChangesAsync();
        }

        await using var verificationContext = CreateContext();
        var stored = await verificationContext.WebhookEvents
            .Where(we => we.Provider == "MercadoPago")
            .ToListAsync();

        Assert.Equal(2, stored.Count);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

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
