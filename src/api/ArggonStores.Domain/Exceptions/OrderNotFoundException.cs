namespace ArggonStores.Domain.Exceptions;

public class OrderNotFoundException : DomainValidationException
{
    public OrderNotFoundException()
    {
    }

    public OrderNotFoundException(string message) : base(message)
    {
    }

    public OrderNotFoundException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
