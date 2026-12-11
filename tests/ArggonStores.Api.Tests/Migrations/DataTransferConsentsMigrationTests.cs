using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

public class DataTransferConsentsMigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<DataTransferConsentsMigrationTests>>, IAsyncLifetime
{
    private const string Sha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private const string UpperSha = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

    private readonly PostgreSqlDatabaseFixture<DataTransferConsentsMigrationTests> _fixture;

    public DataTransferConsentsMigrationTests(PostgreSqlDatabaseFixture<DataTransferConsentsMigrationTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync() => await _fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Up_CreatesTheTableWithItsChecksItsKeysAndCascadeOnDelete()
    {
        await using var connection = await OpenAsync();

        Assert.Equal(
            1L,
            await ScalarAsync<long>(
                connection,
                "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = 'DataTransferConsents';"));
        Assert.Equal(
            3L,
            await ScalarAsync<long>(
                connection,
                """
                SELECT COUNT(*) FROM pg_constraint
                WHERE contype = 'c' AND conname IN (
                    'CK_DataTransferConsents_SubjectKind', 'CK_DataTransferConsents_Subject', 'CK_DataTransferConsents_TextSha256');
                """));
        Assert.Equal(
            3L,
            await ScalarAsync<long>(
                connection,
                """
                SELECT COUNT(*) FROM pg_constraint
                WHERE contype = 'f' AND confdeltype = 'c' AND conname IN (
                    'FK_DataTransferConsents_Customers_CustomerId',
                    'FK_DataTransferConsents_EcommerceOrders_OrderId',
                    'FK_DataTransferConsents_Stores_StoreId');
                """));
        Assert.Equal(
            3L,
            await ScalarAsync<long>(
                connection,
                """
                SELECT COUNT(*) FROM pg_indexes WHERE indexname IN (
                    'IX_DataTransferConsents_CustomerId', 'IX_DataTransferConsents_OrderId', 'IX_DataTransferConsents_StoreId');
                """));
    }

    [Theory]
    [InlineData("SELECT", true)]
    [InlineData("INSERT", true)]
    [InlineData("DELETE", true)]
    [InlineData("UPDATE", false)]
    [InlineData("TRUNCATE", false)]
    [InlineData("REFERENCES", false)]
    [InlineData("TRIGGER", false)]
    public async Task Up_GivesTheApplicationRoleNoWayToChangeARecordedConsent(string privilege, bool granted)
    {
        await using var connection = await OpenAsync();

        Assert.Equal(
            granted,
            await ScalarAsync<bool>(connection, $"SELECT has_table_privilege('arggon_app', 'public.\"DataTransferConsents\"', '{privilege}');"));
    }

    [Fact]
    public async Task EverySubjectShape_IsAccepted()
    {
        var subjects = await SeedSubjectsAsync();

        await using (var context = _fixture.CreateContext())
        {
            context.DataTransferConsents.AddRange(
                DataTransferConsent.ForCustomer(subjects.CustomerId, "Hostinger International Ltd.", "Brasil", "2026-12-11", Sha, "es-AR", DateTime.UtcNow),
                DataTransferConsent.ForOrder(subjects.OrderId, subjects.StoreId, subjects.CustomerId, "Hostinger International Ltd.", "Brasil", "2026-12-11", Sha, "es-AR", DateTime.UtcNow),
                DataTransferConsent.ForOrder(subjects.GuestOrderId, subjects.StoreId, null, "Hostinger International Ltd.", "Brasil", "2026-12-11", Sha, "es-AR", DateTime.UtcNow),
                DataTransferConsent.ForStore(subjects.StoreId, "Hostinger International Ltd.", "Brasil", "2026-12-11", Sha, "es-AR", DateTime.UtcNow));
            await context.SaveChangesAsync();
        }

        await using var connection = await OpenAsync();
        Assert.Equal(4L, await ScalarAsync<long>(connection, "SELECT COUNT(*) FROM \"DataTransferConsents\";"));
    }

    [Theory]
    [InlineData(1, false, false, false, Sha, "CK_DataTransferConsents_Subject")]
    [InlineData(1, true, true, false, Sha, "CK_DataTransferConsents_Subject")]
    [InlineData(1, true, false, true, Sha, "CK_DataTransferConsents_Subject")]
    [InlineData(2, false, true, false, Sha, "CK_DataTransferConsents_Subject")]
    [InlineData(3, true, false, true, Sha, "CK_DataTransferConsents_Subject")]
    [InlineData(3, false, false, false, Sha, "CK_DataTransferConsents_Subject")]
    [InlineData(2, false, true, true, "not-a-digest", "CK_DataTransferConsents_TextSha256")]
    [InlineData(3, false, false, true, UpperSha, "CK_DataTransferConsents_TextSha256")]
    public async Task Insert_OfAConsentThatDoesNotMatchItsSubject_IsRejectedByTheDatabase(
        int subjectKind, bool withCustomer, bool withOrder, bool withStore, string textSha256, string constraint)
    {
        var subjects = await SeedSubjectsAsync();
        await using var connection = await OpenAsync();

        var ex = await Assert.ThrowsAsync<PostgresException>(
            () => InsertRawAsync(
                connection,
                subjectKind,
                withCustomer ? subjects.CustomerId : null,
                withOrder ? subjects.OrderId : null,
                withStore ? subjects.StoreId : null,
                textSha256));

        Assert.Equal(constraint, ex.ConstraintName);
        Assert.Equal(0L, await ScalarAsync<long>(connection, "SELECT COUNT(*) FROM \"DataTransferConsents\";"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(99)]
    public async Task Insert_OfAnUnknownSubjectKind_IsRejectedByTheDatabase(int subjectKind)
    {
        var subjects = await SeedSubjectsAsync();
        await using var connection = await OpenAsync();

        var ex = await Assert.ThrowsAsync<PostgresException>(
            () => InsertRawAsync(connection, subjectKind, null, null, subjects.StoreId, Sha));

        Assert.Contains(
            ex.ConstraintName,
            new[] { "CK_DataTransferConsents_SubjectKind", "CK_DataTransferConsents_Subject" });
        Assert.Equal(0L, await ScalarAsync<long>(connection, "SELECT COUNT(*) FROM \"DataTransferConsents\";"));
    }

    [Fact]
    public async Task HardDeletingAnOrder_AsTheOperationalPurgeDoes_RemovesItsConsents()
    {
        var subjects = await SeedSubjectsAsync();
        await using (var context = _fixture.CreateContext())
        {
            context.DataTransferConsents.AddRange(
                DataTransferConsent.ForOrder(subjects.OrderId, subjects.StoreId, null, "Hostinger International Ltd.", "Brasil", "2026-12-11", Sha, "es-AR", DateTime.UtcNow),
                DataTransferConsent.ForStore(subjects.StoreId, "Hostinger International Ltd.", "Brasil", "2026-12-11", Sha, "es-AR", DateTime.UtcNow));
            await context.SaveChangesAsync();

            var deleted = await context.EcommerceOrders.Where(o => o.Id == subjects.OrderId).ExecuteDeleteAsync();

            Assert.Equal(1, deleted);
        }

        await using var connection = await OpenAsync();
        Assert.Equal(1L, await ScalarAsync<long>(connection, "SELECT COUNT(*) FROM \"DataTransferConsents\" WHERE \"SubjectKind\" = 3;"));
        Assert.Equal(0L, await ScalarAsync<long>(connection, "SELECT COUNT(*) FROM \"DataTransferConsents\" WHERE \"SubjectKind\" = 2;"));
    }

    [Fact]
    public async Task DeletingACustomer_RemovesTheConsentsOfTheAccountAndOfTheirOrders()
    {
        var subjects = await SeedSubjectsAsync();
        await using (var context = _fixture.CreateContext())
        {
            context.DataTransferConsents.AddRange(
                DataTransferConsent.ForCustomer(subjects.CustomerId, "Hostinger International Ltd.", "Brasil", "2026-12-11", Sha, "es-AR", DateTime.UtcNow),
                DataTransferConsent.ForOrder(subjects.OrderId, subjects.StoreId, subjects.CustomerId, "Hostinger International Ltd.", "Brasil", "2026-12-11", Sha, "es-AR", DateTime.UtcNow));
            await context.SaveChangesAsync();
        }

        await using (var connection = await OpenAsync())
        await using (var command = new NpgsqlCommand("DELETE FROM \"Customers\" WHERE \"Id\" = @id;", connection))
        {
            command.Parameters.AddWithValue("id", subjects.CustomerId);
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        }

        await using var check = await OpenAsync();
        Assert.Equal(0L, await ScalarAsync<long>(check, "SELECT COUNT(*) FROM \"DataTransferConsents\";"));
    }

    private async Task<(Guid StoreId, Guid CustomerId, Guid OrderId, Guid GuestOrderId)> SeedSubjectsAsync()
    {
        var storeId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var guestOrderId = Guid.NewGuid();
        await using var context = _fixture.CreateContext();
        context.Stores.Add(new Store(
            storeId, "A", "Addr", null, null, null, null, null, null, $"dtc-{Guid.NewGuid():N}"[..20], DateTime.UtcNow));
        context.Customers.Add(new Customer(customerId, $"{customerId:N}@test.com", "hash", "Shopper", null));
        var order = new EcommerceOrder(
            orderId, storeId, Guid.NewGuid(), $"dtc-{Guid.NewGuid():N}", "Shopper", "shopper@test.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null, 10m, 2.1m, 12.1m, DateTime.UtcNow);
        order.SetCustomer(customerId);
        order.Items.Add(new EcommerceOrderItem(
            Guid.NewGuid(), Guid.NewGuid(), "Manzanas", "7790001", 2.5m, 4m, 0.21m, 10m, 2.1m, 12.1m));
        var guestOrder = new EcommerceOrder(
            guestOrderId, storeId, Guid.NewGuid(), $"dtc-{Guid.NewGuid():N}", "Guest", "guest@test.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null, 10m, 2.1m, 12.1m, DateTime.UtcNow);
        context.EcommerceOrders.AddRange(order, guestOrder);
        await context.SaveChangesAsync();
        return (storeId, customerId, orderId, guestOrderId);
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task InsertRawAsync(
        NpgsqlConnection connection,
        int subjectKind,
        Guid? customerId,
        Guid? orderId,
        Guid? storeId,
        string textSha256)
    {
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO "DataTransferConsents"
                ("Id", "SubjectKind", "CustomerId", "OrderId", "StoreId", "Provider", "Country",
                 "TextVersion", "TextSha256", "Locale", "ConsentedAtUtc")
            VALUES (@id, @kind, @customer, @order, @store, 'Hostinger International Ltd.', 'Brasil',
                    '2026-12-11', @sha, 'es-AR', now());
            """,
            connection);
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("kind", (short)subjectKind);
        command.Parameters.AddWithValue("customer", (object?)customerId ?? DBNull.Value);
        command.Parameters.AddWithValue("order", (object?)orderId ?? DBNull.Value);
        command.Parameters.AddWithValue("store", (object?)storeId ?? DBNull.Value);
        command.Parameters.AddWithValue("sha", textSha256);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }
}
