using Microsoft.EntityFrameworkCore;

namespace ArggonStores.Application.Common;

public interface IDbExceptionInspector
{
    bool IsUniqueViolation(DbUpdateException exception);
    bool IsForeignKeyViolation(DbUpdateException exception);


    bool IsUniqueViolationOn(DbUpdateException exception, string constraintName) => false;
}
