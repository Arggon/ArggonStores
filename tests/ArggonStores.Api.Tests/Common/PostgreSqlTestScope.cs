using System.Data.Common;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Common;

/// <summary>
/// A per-test database scope backed by a single PostgreSQL transaction that is
/// rolled back on dispose. All <see cref="PosDbContext"/> instances created through
/// <see cref="CreateContext"/> share the same underlying connection and transaction,
/// so any mutation a test performs — regardless of how many contexts it opens — is
/// discarded when the scope is disposed. This gives each test in a class a clean
/// database without dropping or re-migrating it between tests.
/// </summary>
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

    /// <summary>
    /// Opens a connection to <paramref name="connectionString"/> and begins a
    /// transaction that will be rolled back when the returned scope is disposed.
    /// </summary>
    public static async Task<PostgreSqlTestScope> BeginAsync(string connectionString)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        var transaction = await connection.BeginTransactionAsync();
        return new PostgreSqlTestScope(connection, transaction);
    }

    /// <summary>
    /// Creates a <see cref="PosDbContext"/> that participates in this scope's
    /// transaction. Multiple contexts created from the same scope see each other's
    /// uncommitted changes and are all rolled back together on dispose.
    /// </summary>
    public PosDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(_connection)
            .Options;

        var context = new PosDbContext(options);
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
