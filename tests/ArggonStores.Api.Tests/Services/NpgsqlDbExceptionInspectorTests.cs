using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Services;

public class NpgsqlDbExceptionInspectorTests
{
    private readonly NpgsqlDbExceptionInspector _inspector = new();

    [Fact]
    public void IsUniqueViolation_WhenPostgresUniqueViolation_ReturnsTrue()
    {
        var exception = new DbUpdateException("Save failed", new PostgresException(
            "duplicate key value violates unique constraint \"IX_CashShifts_CashierId_OpenedAt\"",
            "ERROR", "ERROR", "23505"));

        Assert.True(_inspector.IsUniqueViolation(exception));
    }

    [Fact]
    public void IsUniqueViolation_WhenPostgresForeignKeyViolation_ReturnsFalse()
    {
        var exception = new DbUpdateException("Save failed", new PostgresException(
            "insert or update on table \"CashTransactions\" violates foreign key constraint",
            "ERROR", "ERROR", "23503"));

        Assert.False(_inspector.IsUniqueViolation(exception));
    }

    [Fact]
    public void IsUniqueViolation_WhenInnerExceptionIsNotPostgres_ReturnsFalse()
    {
        var exception = new DbUpdateException("Save failed", new Exception("23505 duplicate key"));

        Assert.False(_inspector.IsUniqueViolation(exception));
    }
}
