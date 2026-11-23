namespace ArggonStores.Domain.Exceptions;






public class OrderConcurrencyException : Exception
{
    public OrderConcurrencyException()
    {
    }

    public OrderConcurrencyException(string message) : base(message)
    {
    }

    public OrderConcurrencyException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
