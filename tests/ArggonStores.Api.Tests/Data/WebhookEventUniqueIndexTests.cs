using ArggonStores.Domain.Entities;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Data;

/// <summary>
/// PostgreSQL-backed tests for the WebhookEvents unique dedup index
/// <c>IX_WebhookEvents_Provider_ProviderReference</c>. EF InMemory does not
/// enforce relational unique indexes, so insert-first deduplication (design D2)
/// must be proven against a real PostgreSQL instance (shared per-class fixture).
/// </summary>
public class WebhookEventUniqueIndexTests : IClassFixture<PostgreSqlDatabaseFixture<WebhookEventUniqueIndexTests>>
{
    private readonly PostgreSqlDatabaseFixture<WebhookEventUniqueIndexTests> _fixture;

    public WebhookEventUniqueIndexTests(PostgreSqlDatabaseFixture<WebhookEventUniqueIndexTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task SaveChanges_DuplicateProviderAndReference_ThrowsDbUpdateException()
    {
        var first = NewWebhookEvent("12345");
        var duplicate = NewWebhookEvent("12345");

        await using var scope = await _fixture.BeginScopeAsync();

        await using (var context = scope.CreateContext())
        {
            context.WebhookEvents.Add(first);
            await context.SaveChangesAsync();
        }

        await using (var context = scope.CreateContext())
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

        await using var scope = await _fixture.BeginScopeAsync();

        await using (var context = scope.CreateContext())
        {
            context.WebhookEvents.AddRange(first, second);
            await context.SaveChangesAsync();
        }

        await using var verificationContext = scope.CreateContext();
        var stored = await verificationContext.WebhookEvents
            .Where(we => we.Provider == "MercadoPago")
            .ToListAsync();

        Assert.Equal(2, stored.Count);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static WebhookEvent NewWebhookEvent(string providerReference) =>
        new(Guid.NewGuid(), "MercadoPago", providerReference, "{\"id\":\"" + providerReference + "\"}", DateTime.UtcNow);
}
