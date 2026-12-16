using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Tests.Common;

public sealed class PostgreSqlDatabaseFixture<TTestClass> : IAsyncLifetime
{
    private string? _connectionString;
    private string? _appRoleConnectionString;
    private string? _databaseName;
    private readonly object _factoryGate = new();
    private readonly Dictionary<string, IAsyncDisposable> _factories = new(StringComparer.Ordinal);

    public string ConnectionString =>
        _connectionString ?? throw new InvalidOperationException($"{nameof(PostgreSqlDatabaseFixture<TTestClass>)} has not been initialized.");

    public string AppRoleConnectionString =>
        _appRoleConnectionString ?? throw new InvalidOperationException($"{nameof(PostgreSqlDatabaseFixture<TTestClass>)} has not been initialized.");

    public string GetConnectionString(bool useAppRole) =>
        useAppRole ? AppRoleConnectionString : ConnectionString;

    public string DatabaseName =>
        _databaseName ?? throw new InvalidOperationException($"{nameof(PostgreSqlDatabaseFixture<TTestClass>)} has not been initialized.");

    public async Task InitializeAsync()
    {
        SharedPostgreSqlContainer.Retain();
        try
        {
            _databaseName = SanitizeDatabaseName(typeof(TTestClass).Name);
            _connectionString = SharedPostgreSqlContainer.GetConnectionString(_databaseName);
            _appRoleConnectionString = SharedPostgreSqlContainer.GetAppRoleConnectionString(_databaseName);

            await SharedPostgreSqlContainer.EnsureAppRoleLoginAsync();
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

    public PosDbContext CreateContext() =>
        CreateContext(useAppRole: false);

    public PosDbContext CreateContext(bool useAppRole)
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(GetConnectionString(useAppRole))
            .Options;

        return new PosDbContext(options);
    }

    public PosDbContext CreateContext(ArggonStores.Domain.Tenancy.ITenantContext tenant) =>
        CreateContext(tenant, useAppRole: false);

    public PosDbContext CreateContext(ArggonStores.Domain.Tenancy.ITenantContext tenant, bool useAppRole)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(GetConnectionString(useAppRole))
            .Options;

        return new PosDbContext(options, tenant);
    }

    public Task<PostgreSqlTestScope> BeginScopeAsync() =>
        BeginScopeAsync(useAppRole: false);

    public Task<PostgreSqlTestScope> BeginScopeAsync(bool useAppRole) =>
        PostgreSqlTestScope.BeginAsync(GetConnectionString(useAppRole));

    public async Task ResetDatabaseAsync()
    {
        await using var context = CreateContext();
        var keepTables = new HashSet<string>(StringComparer.Ordinal)
        {
            "MerchantAgreementDocuments",
        };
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
