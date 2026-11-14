using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Class-scoped fixture that creates one isolated PostgreSQL database per test class and
/// clones it from the run's migrated template (see <see cref="MigratedTemplateDatabase"/>),
/// which migrates the EF schema once instead of once per class. Classes that need an earlier
/// migration opt out with <see cref="RequiresUnmigratedDatabaseAttribute"/> and get the
/// previous per-class <c>MigrateAsync</c> path (also the automatic fallback if the template
/// cannot be built or cloned). Share it via
/// <c>IClassFixture&lt;PostgreSqlDatabaseFixture&lt;TTestClass&gt;&gt;</c>: xUnit
/// instantiates the fixture once per test class, so the database is created exactly once per
/// class (not once per test, as the previous per-test <c>IAsyncLifetime</c> pattern did). The
/// schema is left in place for the whole class.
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
    private readonly object _factoryGate = new();
    private readonly Dictionary<string, IAsyncDisposable> _factories = new(StringComparer.Ordinal);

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
        // Retain before creating/migrating so a concurrent last-release cannot dispose under us.
        // xUnit skips DisposeAsync when InitializeAsync throws — release in catch.
        SharedPostgreSqlContainer.Retain();
        try
        {
            _databaseName = SanitizeDatabaseName(typeof(TTestClass).Name);
            _connectionString = SharedPostgreSqlContainer.GetConnectionString(_databaseName);

            // Fast path: clone the run's migrated template (~0.2 s) instead of replaying the
            // 105 migrations for this class (~2.4 s). Migration tests that migrate to an
            // earlier target opt out; a failed template answers null/false and falls back to
            // the per-class migration below, so this can only ever be slower, never wrong.
            // Even opt-out classes await the template first: it keeps their per-class
            // migrations from racing the template's one-time migration (the #759 index
            // guards are cluster-wide advisory locks).
            var template = await MigratedTemplateDatabase.TryEnsureAsync();
            if (!RequiresUnmigratedDatabase()
                && template is not null
                && await MigratedTemplateDatabase.TryCloneAsync(_databaseName))
            {
                return;
            }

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
            // Dispose the class's shared WebApplicationFactory host(s) before dropping the
            // database so their connection pools are gone when EnsureDeleted runs.
            foreach (var factory in _factories.Values)
            {
                try
                {
                    await factory.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"PostgreSqlDatabaseFixture factory dispose: {ex.GetType().Name}: {ex.Message}");
                }
            }

            _factories.Clear();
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
    /// Returns the factory cached under <paramref name="key"/> for this test class, creating it
    /// once with <paramref name="create"/> on first use and disposing it with the fixture.
    /// xUnit creates a new test class instance per test, so a factory constructed in the
    /// constructor boots a fresh <c>WebApplicationFactory</c> host for every test (~0.5 s
    /// each). The fixture lives for the whole class, so this boots the host once per class;
    /// per-test isolation remains the database reset/transaction scope plus a fresh
    /// <c>HttpClient</c> per test.
    /// </summary>
    public TFactory GetOrCreateFactory<TFactory>(string key, Func<TFactory> create)
        where TFactory : class, IAsyncDisposable
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(create);
        lock (_factoryGate)
        {
            if (_factories.TryGetValue(key, out var existing))
            {
                return (TFactory)existing;
            }

            var factory = create();
            _factories[key] = factory;
            return factory;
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
    /// Append-only / fiscal-archive tables with BEFORE TRUNCATE guards (#1003b) are wiped
    /// via DELETE under a test-only <c>session_replication_role = replica</c> transaction
    /// (owner connection); the prod app role still cannot TRUNCATE or bypass those guards.
    /// </remarks>
    public async Task ResetDatabaseAsync()
    {
        await using var context = CreateContext();
        // Published legal snapshots are append-only seed; leave them for signup evidence.
        var keepTables = new HashSet<string>(StringComparer.Ordinal)
        {
            "MerchantAgreementDocuments",
        };
        // Tables with BEFORE TRUNCATE statement triggers (#1003b). Excluding them from the
        // explicit list is not enough: TRUNCATE ... CASCADE on Stores (and other parents)
        // still pulls them in via FK. Cleanup therefore runs under session_replication_role
        // = replica (test-only, table-owner connection) so user triggers are skipped — the
        // same known owner bypass documented for OrderAttentionHistory. Production app role
        // cannot set that GUC; REVOKE TRUNCATE + the triggers still bind arggon_app.
        var truncateGuardedTables = new HashSet<string>(StringComparer.Ordinal)
        {
            "FiscalArchiveBillingCharges",
            "FiscalArchiveBillingEvents",
            "FiscalArchiveMpPayments",
            "StoreLegalHoldEvents",
            "OperationalPurgeStepAudits",
            "OperationalPurgeAuthorizations",
            "PlatformAudits",
        };
        var tableNames = context.Model.GetEntityTypes()
            .Select(e => (Schema: e.GetSchema(), Table: e.GetTableName()))
            .Where(t => t.Table is not null
                && !keepTables.Contains(t.Table!)
                && !truncateGuardedTables.Contains(t.Table!))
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

        var truncateSql = $"TRUNCATE TABLE {string.Join(", ", tableNames)} RESTART IDENTITY CASCADE;";
        // DELETE the truncate-guarded tables as owner. Row-level append-only triggers on
        // StoreLegalHoldEvents / OperationalPurgeStepAudits also block DELETE, so the same
        // replica role is required for a clean wipe. FiscalArchive* have no row DELETE
        // trigger for the owner, but stay in this path for one consistent cleanup.
        var deleteSql = string.Join(
            " ",
            truncateGuardedTables.Select(t => $"DELETE FROM \"{t}\";"));

        await using var tx = await context.Database.BeginTransactionAsync();
        await context.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = 'replica';");
        await context.Database.ExecuteSqlRawAsync(truncateSql);
        await context.Database.ExecuteSqlRawAsync(deleteSql);
        await tx.CommitAsync();
    }

    private static bool RequiresUnmigratedDatabase() =>
        typeof(TTestClass).IsDefined(typeof(RequiresUnmigratedDatabaseAttribute), inherit: false);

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
