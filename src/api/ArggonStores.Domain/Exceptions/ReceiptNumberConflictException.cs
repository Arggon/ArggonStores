namespace ArggonStores.Domain.Exceptions;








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
