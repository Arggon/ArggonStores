using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Common;

public interface IDbExceptionInspector
{
    bool IsUniqueViolation(DbUpdateException exception);
    bool IsForeignKeyViolation(DbUpdateException exception);

    /// <summary>True when the exception is a unique violation of the named index/constraint.</summary>
    bool IsUniqueViolationOn(DbUpdateException exception, string constraintName) => false;
}
