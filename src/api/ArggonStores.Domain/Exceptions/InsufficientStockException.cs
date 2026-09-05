namespace ArggonStores.Domain.Exceptions;

public class InsufficientStockException : DomainValidationException
{
    public InsufficientStockException()
    {
    }

    public InsufficientStockException(string message) : base(message)
    {
    }

    public InsufficientStockException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
