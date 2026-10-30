using System.Collections.Generic;
using System.Text;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Class-scoped fixture that creates and migrates one isolated PostgreSQL
/// database per test class. Share it via
/// <c>IClassFixture&lt;PostgreSqlDatabaseFixture&lt;TTestClass&gt;&gt;</c>: xUnit
/// instantiates the fixture once per test class, so the database is created and
/// the EF migrations applied exactly once per class (not once per test, as the
/// previous per-test <c>IAsyncLifetime</c> pattern did). The schema is left in
/// place for the whole class.
/// </summary>
/// <remarks>
/// <para>
/// <b>Per-class parallelism.</b> A test class that shares this fixture via
/// <c>IClassFixture&lt;PostgreSqlDatabaseFixture&lt;TTestClass&gt;&gt;</c> and declares no
/// <c>[Collection]</c> attribute lands in its own implicit xUnit collection, and
/// implicit collections run in parallel by default — so this fixture alone gives
/// per-class parallelism. Do not add
/// <c>[assembly: CollectionBehavior(DisableTestParallelization = true)]</c>.
/// Declaring a unique <c>[CollectionDefinition]</c> per class is an alternative
/// with the same parallelism, but adds boilerplate; it is not recommended over
/// <c>IClassFixture&lt;T&gt;</c>.
/// </para>
/// <para>
/// <b>Resetting data between tests.</b> <see cref="BeginScopeAsync"/> wraps direct
/// <see cref="PosDbContext"/> writes in a rolled-back transaction. For
/// <see cref="IntegrationTestFactory"/>-based classes whose writes go through DI on a
/// separate pooled autocommit connection (bypassing that rollback), call
/// <see cref="ResetDatabaseAsync"/> in each test's setup before seeding instead.
/// </para>
/// </remarks>
public sealed class PostgreSqlDatabaseFixture<TTestClass> : IAsyncLifetime
{
    private string? _connectionString;
    private string? _databaseName;

    /// <summary>
    /// Connection string to this class's isolated database. Throws until
    /// <see cref="InitializeAsync"/> has run.
    /// </summary>
    public string ConnectionString =>
        _connectionString ?? throw new InvalidOperationException($"{nameof(PostgreSqlDatabaseFixture<TTestClass>)} has not been initialized.");

    /// <summary>
    /// The unique name of this class's database.
    /// </summary>
    public string DatabaseName =>
        _databaseName ?? throw new InvalidOperationException($"{nameof(PostgreSqlDatabaseFixture<TTestClass>)} has not been initialized.");

    public async Task InitializeAsync()
    {
        // Retain before migrate so a concurrent last-release cannot dispose under us.
        // xUnit skips DisposeAsync when InitializeAsync throws — release in catch.
        SharedPostgreSqlContainer.Retain();
        try
        {
            _databaseName = SanitizeDatabaseName(typeof(TTestClass).Name);
            _connectionString = SharedPostgreSqlContainer.GetConnectionString(_databaseName);

            await using var context = CreateContext();
            await context.Database.MigrateAsync();
        }
        catch
        {
            await SharedPostgreSqlContainer.ReleaseAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        try
        {
            if (_connectionString is not null)
            {
                await using var context = CreateContext();
                await context.Database.EnsureDeletedAsync();
            }
        }
        finally
        {
            await SharedPostgreSqlContainer.ReleaseAsync();
        }
    }

    /// <summary>
    /// Creates a <see cref="PosDbContext"/> against this class's database.
    /// </summary>
    public PosDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

        return new PosDbContext(options);
    }

    /// <summary>
    /// Creates a <see cref="PosDbContext"/> wired to a runtime <see cref="ITenantContext"/>
    /// so ADR-0008 / #1006 S2 <c>HasQueryFilter</c> is active (fail-closed when unset).
    /// </summary>
    public PosDbContext CreateContext(ArggonStores.Domain.Tenancy.ITenantContext tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

        return new PosDbContext(options, tenant);
    }

    /// <summary>
    /// Begins a per-test transaction scope against this class's database. The scope
    /// is rolled back when disposed, discarding any data the test wrote, so the
    /// next test in the class starts from a clean database.
    /// </summary>
    public Task<PostgreSqlTestScope> BeginScopeAsync() =>
        PostgreSqlTestScope.BeginAsync(ConnectionString);

    /// <summary>
    /// Truncates every table in this class's database with <c>CASCADE</c>, so each
    /// test starts from a clean schema with no rows regardless of how the previous
    /// test wrote data — including through the DI-resolved <see cref="PosDbContext"/>
    /// inside an <see cref="IntegrationTestFactory"/>, which bypasses the transaction
    /// rollback of <see cref="BeginScopeAsync"/>. The table list is derived from the EF
    /// model's entity set table names (schema-qualified); <c>CASCADE</c> makes the
    /// truncation FK-safe in any order, and <c>RESTART IDENTITY</c> resets any
    /// DB-generated identity sequences so re-inserts are deterministic. Call it in each
    /// test's setup before seeding.
    /// </summary>
    /// <remarks>
    /// Keeps <c>MerchantAgreementDocuments</c> (migration-seeded published snapshots for
    /// #1004). Same idea as billing's "seed must survive": register and acceptance flows
    /// resolve SHA-256 from that catalog, so wiping it breaks every signup after reset.
    /// Acceptance rows themselves are still truncated.
    /// </remarks>
    public async Task ResetDatabaseAsync()
    {
        await using var context = CreateContext();
        // Published legal snapshots are append-only seed; leave them for signup evidence.
        var keepTables = new HashSet<string>(StringComparer.Ordinal)
        {
            "MerchantAgreementDocuments",
        };
        var tableNames = context.Model.GetEntityTypes()
            .Select(e => (Schema: e.GetSchema(), Table: e.GetTableName()))
            .Where(t => t.Table is not null && !keepTables.Contains(t.Table!))
            .Select(t =>
            {
                var schema = t.Schema;
                var table = t.Table!;
                return schema is null ? $"\"{table}\"" : $"\"{schema}\".\"{table}\"";
            })
            .ToList();

        if (tableNames.Count == 0)
        {
            return;
        }

        var sql = $"TRUNCATE TABLE {string.Join(", ", tableNames)} RESTART IDENTITY CASCADE;";
        await context.Database.ExecuteSqlRawAsync(sql);
    }

    private static string SanitizeDatabaseName(string className)
    {
        var builder = new StringBuilder(className.Length);
        foreach (var c in className)
        {
            builder.Append(char.IsLetterOrDigit(c) ? c : '_');
        }

        if (builder.Length == 0)
        {
            builder.Append("testdb");
        }

        if (builder.Length > 63)
        {
            builder.Length = 63;
        }

        return builder.ToString().ToLowerInvariant();
    }
}
