using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Data;

/// <summary>
/// PostgreSQL-backed tests for the unique index on <see cref="EcommerceOrder.OrderToken"/>
/// (<c>IX_EcommerceOrders_OrderToken</c>). OrderToken is the anonymous lookup key for
/// payment-preference requests; the index must exist, be unique, and tolerate multiple
/// NULLs for legacy orders without a token.
/// </summary>
public class EcommerceOrderTokenIndexTests : IClassFixture<PostgreSqlDatabaseFixture<EcommerceOrderTokenIndexTests>>
{
    private readonly PostgreSqlDatabaseFixture<EcommerceOrderTokenIndexTests> _fixture;

    public EcommerceOrderTokenIndexTests(PostgreSqlDatabaseFixture<EcommerceOrderTokenIndexTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Migrations_CreateUniqueIndexOnOrderToken()
    {
        await using var context = _fixture.CreateContext();
        var connection = context.Database.GetDbConnection();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT ix.indisunique
            FROM pg_indexes ixv
            JOIN pg_class c ON c.relname = ixv.indexname
            JOIN pg_index ix ON ix.indexrelid = c.oid
            WHERE ixv.tablename = 'EcommerceOrders'
              AND ixv.indexdef LIKE '%OrderToken%'
            """;

        await connection.OpenAsync();
        var unique = await command.ExecuteScalarAsync();

        Assert.NotNull(unique);
        Assert.True((bool)unique!, "EcommerceOrders.OrderToken must have a unique index.");
    }

    [Fact]
    public async Task SaveChanges_DuplicateOrderToken_ThrowsDbUpdateException()
    {
        await using var scope = await _fixture.BeginScopeAsync();

        await using (var context = scope.CreateContext())
        {
            context.EcommerceOrders.Add(NewOrder("token-dup"));
            await context.SaveChangesAsync();
        }

        await using (var context = scope.CreateContext())
        {
            context.EcommerceOrders.Add(NewOrder("token-dup"));

            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task SaveChanges_MultipleOrdersWithoutToken_InsertSuccessfully()
    {
        await using var scope = await _fixture.BeginScopeAsync();

        await using (var context = scope.CreateContext())
        {
            context.EcommerceOrders.AddRange(NewOrder(null), NewOrder(null));
            await context.SaveChangesAsync();
        }

        await using var verificationContext = scope.CreateContext();
        var stored = await verificationContext.EcommerceOrders
            .Where(o => o.OrderToken == null)
            .ToListAsync();

        Assert.Equal(2, stored.Count);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static EcommerceOrder NewOrder(string? orderToken) =>
        new(
            Guid.NewGuid(),
            storeId: Guid.NewGuid(),
            sourceCartId: Guid.NewGuid(),
            orderToken: orderToken!,
            customerName: "Test",
            customerEmail: "test@example.com",
            customerPhone: null,
            fulfillmentMethod: FulfillmentMethod.Pickup,
            shippingAddressLine1: null,
            shippingAddressLine2: null,
            city: null,
            stateOrProvince: null,
            postalCode: null,
            notes: null,
            subTotal: 10m,
            taxTotal: 0m,
            total: 10m,
            createdAt: DateTime.UtcNow);
}
