namespace ArggonStores.Domain.Exceptions;

public class InvalidStatusException : DomainValidationException
{
    public InvalidStatusException()
    {
    }

    public InvalidStatusException(string message) : base(message)
    {
    }

    public InvalidStatusException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
