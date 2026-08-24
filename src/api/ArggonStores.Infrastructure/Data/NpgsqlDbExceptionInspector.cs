using ArggonStores.Application.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Infrastructure.Data;

public class NpgsqlDbExceptionInspector : IDbExceptionInspector
{
    public bool IsUniqueViolation(DbUpdateException exception)
    {
        return exception.GetBaseException() is PostgresException postgresException
            && postgresException.SqlState == PostgresErrorCodes.UniqueViolation;
    }

    public bool IsForeignKeyViolation(DbUpdateException exception)
    {
        return exception.GetBaseException() is PostgresException postgresException
            && postgresException.SqlState == PostgresErrorCodes.ForeignKeyViolation;
    }
}
