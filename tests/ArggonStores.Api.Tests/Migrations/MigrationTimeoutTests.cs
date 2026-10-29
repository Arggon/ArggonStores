using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// #826 (c): the prod migrations connection (scripts/deploy/apply-migrations.sh) carries a
/// bounded <c>Command Timeout</c> and <c>Options=-c lock_timeout=...</c>. Checks that the
/// design-time factory honors the former and that the session default from the latter still
/// yields to a migration's own <c>SET lock_timeout = 0</c> (CREATE INDEX CONCURRENTLY, #799/#800)
/// and comes back on <c>RESET</c>.
/// </summary>
public class MigrationTimeoutTests : IAsyncLifetime
{
    public Task InitializeAsync()
    {
        SharedPostgreSqlContainer.Retain();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => SharedPostgreSqlContainer.ReleaseAsync();

    [Theory]
    [InlineData("Host=h;Database=d", 0)]
    [InlineData("Host=h;Database=d;Command Timeout=0", 0)]
    [InlineData("Host=h;Database=d;Command Timeout=900", 900)]
    [InlineData("Host=h;Database=d;CommandTimeout=60", 60)]
    public void DesignTimeCommandTimeout_HonorsExplicitValue_DefaultsToNone(string connectionString, int expected)
    {
        Assert.Equal(expected, PosDbContextFactory.DesignTimeCommandTimeout(connectionString));
        using var context = new PosDbContext(PosDbContextFactory.CreateOptions(connectionString));
        Assert.Equal(expected, context.Database.GetCommandTimeout());
    }

    [Fact]
    public async Task StartupLockTimeout_AppliesToSession_YieldsToSetAndReturnsOnReset()
    {
        var connectionString = SharedPostgreSqlContainer.GetConnectionString("postgres")
            + ";Command Timeout=900;Options=-c lock_timeout=5s";
        await using var context = new PosDbContext(PosDbContextFactory.CreateOptions(connectionString));
        Assert.Equal(900, context.Database.GetCommandTimeout());

        await context.Database.OpenConnectionAsync();
        try
        {
            var connection = (NpgsqlConnection)context.Database.GetDbConnection();
            Assert.Equal("5s", await ShowAsync(connection));
            await context.Database.ExecuteSqlRawAsync("SET lock_timeout = 0;");
            Assert.Equal("0", await ShowAsync(connection));
            await context.Database.ExecuteSqlRawAsync("RESET lock_timeout;");
            Assert.Equal("5s", await ShowAsync(connection));
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    [Fact]
    public async Task StartupLockTimeout_FailsFastBehindAHeldLock()
    {
        var baseConnection = SharedPostgreSqlContainer.GetConnectionString("postgres");
        await using var holder = new NpgsqlConnection(baseConnection);
        await holder.OpenAsync();
        await using (var create = new NpgsqlCommand("CREATE TABLE IF NOT EXISTS lock_timeout_826 (id int);", holder))
        {
            await create.ExecuteNonQueryAsync();
        }

        await using var tx = await holder.BeginTransactionAsync();
        await using (var lockCmd = new NpgsqlCommand("LOCK TABLE lock_timeout_826 IN ACCESS SHARE MODE;", holder, tx))
        {
            await lockCmd.ExecuteNonQueryAsync();
        }

        await using var migrator = new NpgsqlConnection(baseConnection + ";Options=-c lock_timeout=200ms");
        await migrator.OpenAsync();
        var started = DateTime.UtcNow;
        var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var ddl = new NpgsqlCommand("ALTER TABLE lock_timeout_826 ADD COLUMN x int;", migrator);
            await ddl.ExecuteNonQueryAsync();
        });
        Assert.Equal(PostgresErrorCodes.LockNotAvailable, ex.SqlState);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));

        await tx.RollbackAsync();
        await using var drop = new NpgsqlCommand("DROP TABLE IF EXISTS lock_timeout_826;", holder);
        await drop.ExecuteNonQueryAsync();
    }

    private static async Task<string> ShowAsync(NpgsqlConnection connection)
    {
        await using var cmd = new NpgsqlCommand("SHOW lock_timeout;", connection);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }
}
