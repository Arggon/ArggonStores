namespace ArggonStores.Domain.Exceptions;











public class CartConcurrencyException : Exception
{
    public CartConcurrencyException()
    {
    }

    public CartConcurrencyException(string message) : base(message)
    {
    }

    public CartConcurrencyException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
