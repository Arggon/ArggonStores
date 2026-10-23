namespace ArggonStores.Domain.Exceptions;

/// <summary>
/// The order was changed by a concurrent writer (order row lock or the unique
/// Sale(OrderId) index) and the requested transition
/// no longer applies. Retryable; mapped to HTTP 409.
/// </summary>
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
