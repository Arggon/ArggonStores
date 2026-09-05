using ArggonStores.Domain.Entities;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Data;

/// <summary>
/// PostgreSQL-backed tests for the WebhookEvents unique dedup index
/// <c>IX_WebhookEvents_Provider_StoreId_ProviderReference</c> (design D4). EF InMemory
/// does not enforce relational unique indexes, so insert-first deduplication must be
/// proven against a real PostgreSQL instance (shared per-class fixture).
/// </summary>
public class WebhookEventUniqueIndexTests : IClassFixture<PostgreSqlDatabaseFixture<WebhookEventUniqueIndexTests>>
{
    private readonly PostgreSqlDatabaseFixture<WebhookEventUniqueIndexTests> _fixture;

    private static readonly Guid StoreA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid StoreB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    public WebhookEventUniqueIndexTests(PostgreSqlDatabaseFixture<WebhookEventUniqueIndexTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task SaveChanges_DuplicateProviderStoreAndReference_ThrowsDbUpdateException()
    {
        var first = NewWebhookEvent("12345", StoreA);
        var duplicate = NewWebhookEvent("12345", StoreA);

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
        var first = NewWebhookEvent("12345", StoreA);
        var second = NewWebhookEvent("67890", StoreA);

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

    [Fact]
    public async Task SaveChanges_SameReferenceDifferentStores_InsertsBothRows()
    {
        var storeAEvent = NewWebhookEvent("12345", StoreA);
        var storeBEvent = NewWebhookEvent("12345", StoreB);

        await using var scope = await _fixture.BeginScopeAsync();

        await using (var context = scope.CreateContext())
        {
            context.WebhookEvents.AddRange(storeAEvent, storeBEvent);
            await context.SaveChangesAsync();
        }

        await using var verificationContext = scope.CreateContext();
        var stored = await verificationContext.WebhookEvents
            .Where(we => we.Provider == "MercadoPago" && we.ProviderReference == "12345")
            .ToListAsync();

        Assert.Equal(2, stored.Count);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static WebhookEvent NewWebhookEvent(string providerReference, Guid? storeId = null) =>
        new(Guid.NewGuid(), "MercadoPago", providerReference, "{\"id\":\"" + providerReference + "\"}", DateTime.UtcNow, storeId);
}
