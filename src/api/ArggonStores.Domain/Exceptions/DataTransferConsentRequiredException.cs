namespace ArggonStores.Domain.Exceptions;

public class DataTransferConsentRequiredException : DomainValidationException
{
    public DataTransferConsentRequiredException(string code, string message) : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
