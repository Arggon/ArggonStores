namespace ArggonStores.Domain.Exceptions;

public class CartNotFoundException : DomainValidationException
{
    public CartNotFoundException()
    {
    }

    public CartNotFoundException(string message) : base(message)
    {
    }

    public CartNotFoundException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
