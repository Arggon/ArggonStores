using System.Data.Common;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Common;

public sealed class PostgreSqlTestScope : IAsyncDisposable
{
    private readonly NpgsqlConnection _connection;
    private readonly DbTransaction _transaction;
    private bool _disposed;

    private PostgreSqlTestScope(NpgsqlConnection connection, DbTransaction transaction)
    {
        _connection = connection;
        _transaction = transaction;
    }

    public static Task<PostgreSqlTestScope> BeginAsync(string connectionString) =>
        BeginAsync(connectionString, useAppRole: false);

    public static async Task<PostgreSqlTestScope> BeginAsync(string connectionString, bool useAppRole)
    {
        var effectiveConnectionString = useAppRole
            ? SharedPostgreSqlContainer.ToAppRoleConnectionString(connectionString)
            : connectionString;
        var connection = new NpgsqlConnection(effectiveConnectionString);
        await connection.OpenAsync();
        var transaction = await connection.BeginTransactionAsync();
        return new PostgreSqlTestScope(connection, transaction);
    }

    public PosDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(_connection)
            .Options;

        var context = new PosDbContext(options);
        context.Database.UseTransaction(_transaction);
        return context;
    }

    public PosDbContext CreateContext(ITenantContext tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(_connection)
            .Options;

        var context = new PosDbContext(options, tenant);
        context.Database.UseTransaction(_transaction);
        return context;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _transaction.RollbackAsync();
        await _transaction.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
