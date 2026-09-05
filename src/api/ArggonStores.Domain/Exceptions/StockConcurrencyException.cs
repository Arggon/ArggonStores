namespace ArggonStores.Domain.Exceptions;

public class StockConcurrencyException : DomainValidationException
{
    public StockConcurrencyException()
    {
    }

    public StockConcurrencyException(string message) : base(message)
    {
    }

    public StockConcurrencyException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
