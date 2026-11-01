namespace ArggonStores.Domain.Exceptions;

/// <summary>
/// #1093 S4 — catalog write lost a unique constraint race (Postgres 23505).
/// Controllers map this to HTTP 409 Conflict.
/// </summary>
public sealed class PlatformCatalogConflictException : Exception
{
    public const string UniqueViolationSqlState = "23505";

    public PlatformCatalogConflictException(string message)
        : base(message)
    {
    }

    public PlatformCatalogConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public string SqlState => UniqueViolationSqlState;
}
