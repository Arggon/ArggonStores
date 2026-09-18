namespace ArggonStores.Domain.Exceptions;

/// <summary>
/// Raised when a sale cannot be assigned a unique receipt number for its store
/// within the configured retry budget: concurrent same-store sales collide on
/// the (StoreId, ReceiptNumber) unique index and every retry computed an
/// already-taken number. Expected operational failure — controllers map it to
/// HTTP 409 Conflict, never to a 500.
/// </summary>
public class ReceiptNumberConflictException : Exception
{
    public ReceiptNumberConflictException()
    {
    }

    public ReceiptNumberConflictException(string message) : base(message)
    {
    }

    public ReceiptNumberConflictException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
