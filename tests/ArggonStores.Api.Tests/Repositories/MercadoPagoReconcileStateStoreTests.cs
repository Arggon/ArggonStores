using ArggonStores.Application.Orders;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Repositories;

public sealed class MercadoPagoReconcileStateStoreTests
    : IClassFixture<IsolatedPostgreSqlDatabaseFixture<MercadoPagoReconcileStateStoreTests>>, IAsyncLifetime
{
    private const string AppLogin = "mp_state_app";
    private const string AppPassword = "mp-state-app-test";

    private static readonly DateTime FirstSweep = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime FirstRaisedAt = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly IsolatedPostgreSqlDatabaseFixture<MercadoPagoReconcileStateStoreTests> _fixture;

    public MercadoPagoReconcileStateStoreTests(
        IsolatedPostgreSqlDatabaseFixture<MercadoPagoReconcileStateStoreTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await using var context = _fixture.CreateContext();
        await context.Database.ExecuteSqlRawAsync("""DELETE FROM "MercadoPagoReconcileStates";""");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ReadAsync_WithoutARow_ReturnsAnEmptyState()
    {
        var store = CreateStore();

        var state = await store.ReadAsync(CancellationToken.None);

        Assert.Equal(new MercadoPagoReconcileState(null, null, 0), state);
        Assert.Null(await store.LastDoubleChargeRaisedAtAsync(CancellationToken.None));
    }

    [Fact]
    public async Task RecordOkAsync_CountsDriftingSweeps_AndResetsTheCountOnACleanSweep()
    {
        var store = CreateStore();
        await store.RecordErrorAsync(FirstSweep, CancellationToken.None);

        await store.RecordOkAsync(FirstSweep.AddMinutes(15), madeNoProgress: false, CancellationToken.None);
        await store.RecordOkAsync(FirstSweep.AddMinutes(30), madeNoProgress: true, CancellationToken.None);
        await store.RecordOkAsync(FirstSweep.AddMinutes(45), madeNoProgress: true, CancellationToken.None);
        await store.RecordOkAsync(FirstSweep.AddMinutes(60), madeNoProgress: true, CancellationToken.None);

        var drifting = await store.ReadAsync(CancellationToken.None);
        Assert.Equal(new MercadoPagoReconcileState(FirstSweep.AddMinutes(60), FirstSweep, 3), drifting);

        await store.RecordOkAsync(FirstSweep.AddMinutes(75), madeNoProgress: false, CancellationToken.None);

        var clean = await store.ReadAsync(CancellationToken.None);
        Assert.Equal(new MercadoPagoReconcileState(FirstSweep.AddMinutes(75), FirstSweep, 0), clean);
    }

    [Fact]
    public async Task RecordOkAsync_FirstSweepThatDrifts_CountsIt()
    {
        var store = CreateStore();

        await store.RecordOkAsync(FirstSweep, madeNoProgress: true, CancellationToken.None);

        var state = await store.ReadAsync(CancellationToken.None);
        Assert.Equal(new MercadoPagoReconcileState(FirstSweep, null, 1), state);
    }

    [Fact]
    public async Task RecordErrorAsync_MovesOnlyTheErrorTime()
    {
        var store = CreateStore();
        await store.RecordOkAsync(FirstSweep, madeNoProgress: true, CancellationToken.None);

        await store.RecordErrorAsync(FirstSweep.AddMinutes(15), CancellationToken.None);
        await store.RecordErrorAsync(FirstSweep.AddMinutes(30), CancellationToken.None);

        var state = await store.ReadAsync(CancellationToken.None);
        Assert.Equal(new MercadoPagoReconcileState(FirstSweep, FirstSweep.AddMinutes(30), 1), state);
    }

    [Fact]
    public async Task RecordErrorAsync_WithoutARow_StoresTheErrorTime()
    {
        var store = CreateStore();

        await store.RecordErrorAsync(FirstSweep, CancellationToken.None);

        var state = await store.ReadAsync(CancellationToken.None);
        Assert.Equal(new MercadoPagoReconcileState(null, FirstSweep, 0), state);
    }

    [Fact]
    public async Task ApplicationRole_RecordsAndReadsState_ButCannotDeleteIt()
    {
        var appConnectionString = await CreateAppRoleConnectionStringAsync();
        var store = CreateStore(appConnectionString);

        await store.RecordErrorAsync(FirstSweep, CancellationToken.None);
        await store.RecordOkAsync(FirstSweep.AddMinutes(15), madeNoProgress: true, CancellationToken.None);

        var state = await store.ReadAsync(CancellationToken.None);
        Assert.Equal(new MercadoPagoReconcileState(FirstSweep.AddMinutes(15), FirstSweep, 1), state);
        Assert.Null(await store.LastDoubleChargeRaisedAtAsync(CancellationToken.None));

        await using var app = new NpgsqlConnection(appConnectionString);
        await app.OpenAsync();
        var ex = await Assert.ThrowsAsync<PostgresException>(
            () => ExecAsync(app, """DELETE FROM "MercadoPagoReconcileStates";"""));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    public async Task LastDoubleChargeRaisedAtAsync_ReturnsTheNewestRaisedDoubleCharge()
    {
        await using (var context = _fixture.CreateContext())
        {
            await ReconcileSeed.AddAttentionAsync(
                context, OrderAttentionEvent.Raised, OrderAttentionReason.DoubleCharge, FirstRaisedAt);
            await ReconcileSeed.AddAttentionAsync(
                context, OrderAttentionEvent.Raised, OrderAttentionReason.RefundRequired, FirstRaisedAt.AddHours(1));
            await ReconcileSeed.AddAttentionAsync(
                context, OrderAttentionEvent.Raised, OrderAttentionReason.DoubleCharge, FirstRaisedAt.AddMinutes(30));
            await ReconcileSeed.AddAttentionAsync(
                context, OrderAttentionEvent.Resolved, OrderAttentionReason.DoubleCharge, FirstRaisedAt.AddHours(2));
        }

        var store = CreateStore();

        var raisedAt = await store.LastDoubleChargeRaisedAtAsync(CancellationToken.None);

        Assert.Equal(FirstRaisedAt.AddMinutes(30), raisedAt);
    }

    private MercadoPagoReconcileStateStore CreateStore(string? connectionString = null) =>
        new(new PosDbContext(new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(connectionString ?? _fixture.ConnectionString)
            .Options));

    private async Task<string> CreateAppRoleConnectionStringAsync()
    {
        await using var owner = new NpgsqlConnection(
            IsolatedPostgreSqlCluster<MercadoPagoReconcileStateStoreTests>.GetConnectionString("postgres"));
        await owner.OpenAsync();
        await ExecAsync(owner, $"CREATE ROLE {AppLogin} LOGIN PASSWORD '{AppPassword}' IN ROLE arggon_app;");

        return new NpgsqlConnectionStringBuilder(_fixture.ConnectionString)
        {
            Username = AppLogin,
            Password = AppPassword,
            Pooling = false,
        }.ConnectionString;
    }

    private static async Task ExecAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
