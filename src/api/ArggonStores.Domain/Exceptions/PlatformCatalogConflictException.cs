namespace ArggonStores.Domain.Exceptions;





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
